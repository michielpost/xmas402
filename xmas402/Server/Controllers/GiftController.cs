using Microsoft.AspNetCore.Mvc;
using x402;
using x402.Core.Enums;
using x402.Core.Models;
using x402.Core.Models.v2;
using xmas402.Database;
using xmas402.Database.Models;
using xmas402.Server.Extensions;
using xmas402.Services;
using xmas402.Shared;
using SharedGift = xmas402.Shared.Models.Gift;

namespace xmas402.Server.Controllers;

/// <summary>
/// Give and receive gifts
/// </summary>
[ApiController]
[Route("[controller]")]
public class GiftController(ApplicationDbContext dbContext,
    GiftService giftService,
    ILogger<GiftController> logger,
    X402HandlerV2 x402Handler) : ControllerBase
{
    /// <summary>
    /// USDC has 6 decimals, so one cent is 10,000 atomic units.
    /// Amounts are always exchanged as integer atomic units, never as floating point dollars.
    /// </summary>
    private const int AtomicUnitsPerCent = 10_000;
    private const int MinCents = 100;
    private const int MaxCents = 200;

    private const string DefaultGiftType = "AI Giftcard";

    private static readonly SemaphoreSlim GiftLock = new(1, 1);

    /// <summary>
    /// Give an xmas gift on xmas402.com.
    /// The payment requirements are dynamic and can change over time.
    /// </summary>
    /// <remarks>
    /// Called without a valid X-PAYMENT header, the endpoint answers 402 Payment Required with the
    /// x402 payment requirements for the next gift in the chain. Once the payment has settled the gift
    /// is stored and the endpoint answers 200 with a <see cref="GiftResponse"/>.
    /// </remarks>
    /// <param name="gift">Gift type to give, at most 16 characters.</param>
    /// <param name="cancellationToken">Cancellation token of the current request.</param>
    [HttpGet]
    [Route("send-gift")]
    [ProducesResponseType(typeof(GiftResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status402PaymentRequired)]
    public async Task<GiftResponse?> SendGift([FromQuery] string? gift, CancellationToken cancellationToken)
    {
        gift = LimitTo16(string.IsNullOrWhiteSpace(gift) ? DefaultGiftType : gift);

        await GiftLock.WaitAsync(cancellationToken);
        try
        {
            var lastGift = await giftService.GetLastGift();

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            var shortIp = ip is { Length: > 16 } v ? v[..16] : ip;

            var payReq = new PaymentRequirementsBasic
            {
                //Asset = "0x036CbD53842c5426634e7929541eC2318f3dCF7e", //Testnet
                Asset = "0x833589fCD6eDb6E08f4c7C32D4f71b54bdA02913", //Mainnet
                Amount = lastGift.NextValue,
                PayTo = lastGift.From,
            };

            var x402Result = await x402Handler.HandleX402Async(
                new PaymentRequiredInfo
                {
                    Accepts = [payReq],
                    Resource = new ResourceInfoBasic
                    {
                        Description = "Give a gift and join the queue to receive a gift",
                        MimeType = "application/json",
                        // Overwrite so that it does not contain the query string
                        Resource = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}{HttpContext.Request.Path}".ToLowerInvariant(),
                        // Discovery metadata for the x402 Bazaar, used by agents that search for payable APIs
                        ServiceName = "xmas402 Gift Chain",
                        Tags = ["gifts", "christmas", "x402", "usdc", "base"],
                        IconUrl = "https://www.xmas402.com/logo.png"
                    },
                    Discoverable = true
                },
                SettlementMode.Pessimistic,
                onSetOutputSchema: (context, reqs, schema) =>
                {
                    schema.Input ??= new();

                    schema.Input.Method = "GET";

                    //Manually set the input schema
                    schema.Input.QueryParams = new Dictionary<string, object>
                    {
                        {
                            nameof(gift),
                            new FieldDefenition
                            {
                                Required = false,
                                Description = "Gift type (max length: 16)",
                                Type = "string"
                            }
                        }
                    };

                    schema.Output = new
                    {
                        type = "object",
                        properties = new
                        {
                            success = new { type = "boolean" },
                            error = new { type = "string" }
                        }
                    };

                    return schema;
                });

            if (!x402Result.CanContinueRequest)
            {
                // HandleX402Async has already written the 402 challenge (or the settlement error) to the response.
                LogRejectedRequest(x402Result, gift);
                return null;
            }

            var payer = x402Result.VerificationResponse?.Payer ?? "Unknown";

            try
            {
                //Save message to db
                var dbGift = new Gift
                {
                    GiftType = gift,
                    CreatedDateTime = DateTimeOffset.UtcNow,
                    From = payer,
                    To = payReq.PayTo,
                    Asset = payReq.Asset,
                    Network = x402Result.SettlementResponse?.Network,
                    Transaction = x402Result.SettlementResponse?.Transaction,
                    Value = payReq.Amount,
                    NextValue = GetRandomAmountInAtomicUnits(),
                    Ip = shortIp
                };

                dbContext.Gifts.Add(dbGift);
                await dbContext.SaveChangesAsync();

                logger.LogInformation("Gift {GiftType} received from {Payer}, next amount {NextAmount}",
                    gift, payer, dbGift.NextValue);
            }
            catch (Exception ex)
            {
                // The payment has already settled at this point, so make sure the failure is traceable.
                logger.LogError(ex, "Storing gift {GiftType} paid by {Payer} failed", gift, payer);
                return new GiftResponse { Success = false, Error = "The gift could not be stored." };
            }

            return new GiftResponse { Success = true };
        }
        finally
        {
            GiftLock.Release();
        }
    }

    /// <summary>
    /// The public gift ledger, most recent first. Free of charge so that agents can inspect the chain.
    /// </summary>
    /// <param name="limit">Maximum number of gifts to return, between 1 and 100.</param>
    [HttpGet]
    [Route("")]
    [ProducesResponseType(typeof(List<SharedGift>), StatusCodes.Status200OK)]
    public async Task<List<SharedGift>> GetGifts([FromQuery] int limit = 100)
    {
        var gifts = await giftService.GetAll(Math.Clamp(limit, 1, 100));

        return [.. gifts.Select(GiftExtensions.ToGift)];
    }

    /// <summary>
    /// The head of the chain: the participant who gave the last gift (the address to pay) and the amount
    /// of the next gift. Free of charge so that agents can plan a payment.
    /// </summary>
    [HttpGet]
    [Route("last-gift")]
    [ProducesResponseType(typeof(SharedGift), StatusCodes.Status200OK)]
    public async Task<SharedGift> GetLastGift()
    {
        var lastGift = await giftService.GetLastGift();

        return lastGift.ToGift();
    }

    private void LogRejectedRequest(X402ProcessingResult result, string giftType)
    {
        if (result.PaymentPayload is { } payload)
        {
            // A payment header was supplied but does not match what was offered.
            logger.LogWarning("Payment rejected for gift {GiftType}: {Error} " +
                "Scheme={Scheme} Network={Network} Amount={Amount} Asset={Asset} PayTo={PayTo} " +
                "AuthorizationTo={AuthorizationTo} AuthorizationValue={AuthorizationValue}",
                giftType,
                result.Error,
                payload.Accepted.Scheme,
                payload.Accepted.Network,
                payload.Accepted.Amount,
                payload.Accepted.Asset,
                payload.Accepted.PayTo,
                payload.Payload?.Authorization?.To,
                payload.Payload?.Authorization?.Value);
        }
        else
        {
            // No payment header at all: this is the normal first call of every client, not an error.
            logger.LogDebug("Payment required for gift {GiftType}: {Error}", giftType, result.Error);
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            foreach (var requirement in result.PaymentRequirements)
            {
                logger.LogDebug("Offered payment requirement: Scheme={Scheme} Network={Network} " +
                    "Amount={Amount} Asset={Asset} PayTo={PayTo}",
                    requirement.Scheme,
                    requirement.Network,
                    requirement.Amount,
                    requirement.Asset,
                    requirement.PayTo);
            }
        }
    }

    /// <summary>
    /// Random amount for the next gift in the chain: a whole number of cents between $1.00 and $2.00,
    /// expressed in USDC atomic units.
    /// </summary>
    public static string GetRandomAmountInAtomicUnits()
    {
        var cents = Random.Shared.Next(MinCents, MaxCents + 1);
        return ((long)cents * AtomicUnitsPerCent).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Truncates a gift type to the 16 characters the database allows after removing control characters.
    /// </summary>
    public static string LimitTo16(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        var withoutControlCharacters = new string([.. input.Where(c => !char.IsControl(c))]);
        var trimmed = withoutControlCharacters.Trim();

        return trimmed.Length <= 16
            ? trimmed
            : trimmed[..16];
    }
}
