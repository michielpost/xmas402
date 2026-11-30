# AGENTS.md

Guidance for coding agents working in this repository.

## What this is

xmas402 is a gift chain on Base that demonstrates the x402 protocol (HTTP `402 Payment Required`):

1. A visitor calls `GET /gift/send-gift`. The server answers `402` with the payment requirements for the next gift.
2. The visitor pays a random 1.00-2.00 USDC amount to the previous participant.
3. The visitor repeats the request with the `PAYMENT-SIGNATURE` header. The payment is settled through the
   facilitator, the gift is stored in SQLite, and the visitor becomes the next `payTo`.

| Project | Purpose |
| --- | --- |
| `xmas402/Server` | ASP.NET Core host: REST API, gRPC-Web services, EF Core migrations at startup, static Blazor assets. |
| `xmas402/Client` | Blazor WebAssembly UI, published standalone to Cloudflare Pages. |
| `xmas402/Shared` | Models, gRPC service contracts and API response types shared by both. |
| `xmas402.Database` | `ApplicationDbContext`, entities and EF Core migrations. |
| `xmas402.Services` | Data access used by controllers and gRPC services. |

## Commands

```bash
# Build everything
dotnet build xmas402.slnx -c Debug

# Run the server (serves the API and the Blazor client on one origin)
dotnet run --project xmas402/Server

# Publish the standalone client (what cloudflarebuild.sh does)
dotnet publish xmas402/Client -c Release
```

Run the server against a throwaway database so the repository stays clean:

```powershell
$env:ConnectionStrings__DefaultConnection = "Data Source=$env:TEMP\xmas402-local.db"
$env:Database__BackupDirectory = "$env:TEMP\xmas402-backups"
dotnet run --project xmas402/Server --urls http://localhost:5199
```

Smoke test (expected: `402` with a base64 `PAYMENT-REQUIRED` header, then a `200` JSON array and object):

```bash
curl -i "http://localhost:5199/gift/send-gift?gift=Test"
curl -i "http://localhost:5199/gift?limit=3"
curl -i "http://localhost:5199/gift/last-gift"
```

There is no test project. Verify changes with a build plus a request against a running server.

## Architecture notes

- Payment handling goes through `X402HandlerV2.HandleX402Async` in `GiftController`. When
  `X402ProcessingResult.CanContinueRequest` is `false` the handler has already written the response, so return
  `null` immediately. Never write to `Response` yourself in that path.
- `SettlementMode.Pessimistic` is used, so the gift is stored only after the facilitator confirms settlement.
- `GiftController.GiftLock` serializes `send-gift`; the amount handed out depends on the previous gift, so
  concurrent writes would break the chain.
- The 402 challenge carries x402 Bazaar discovery metadata (`ServiceName`, `Tags`, `IconUrl`) plus an input
  and output schema. Keep it accurate when parameters or responses change.
- `GET /gift` and `GET /gift/last-gift` are free, read-only endpoints for agents; they return
  `xmas402.Shared.Models.Gift`, which deliberately omits the stored IP address.
- `referral` is an optional `send-gift` query parameter: a name or code of at most 32 characters (control
  characters stripped) that lets a promotion referrer prove which payments they brought in. It is stored on the
  gift, published as `Referral` in the shared model, and filterable with `GET /gift?referral=<name>` (matched
  case-insensitively). It never influences the amount.
- Database schema changes are EF Core migrations in `xmas402.Database/Migrations`; the server applies pending
  migrations at startup. Add one with
  `dotnet ef migrations add <Name> --project xmas402.Database --startup-project xmas402/Server`.

## Invariants

- **Money is integer atomic units.** USDC has 6 decimals; amounts cross the wire as decimal strings such as
  `"1000000"` (= 1.00 USDC). Never use `double` or `float` for amounts, and always format with
  `CultureInfo.InvariantCulture` so a Dutch or German server locale cannot emit commas.
- **Amount range** is a whole number of cents between `100` and `200` per gift
  (`GiftController.MinCents`/`MaxCents`), so a naive retry never charges cents that do not exist.
- **Gift types are at most 16 characters** after control characters are stripped (`LimitTo16`).
- **The ledger is public.** Addresses, amounts and transaction hashes are published on the site. Do not add
  personal data, and never expose the `Ip` column through an API or the UI.
- **Secrets and data stay out of git.** `App_Data` (SQLite database and backups) is git ignored; configuration
  arrives from app settings or environment variables (`ConnectionStrings__DefaultConnection`, `FacilitatorUrl`).
- **Log levels carry meaning.** A missing payment header is a normal `Debug` event; a rejected payment payload
  is a `Warning`; only storage failures are `Error`.

## Agent-facing surface

These files describe the protocol to crawlers and AI agents. Keep them consistent with the code when endpoints
or the payment flow change:

- `xmas402/Client/wwwroot/llms.txt` - plain text protocol contract (`/llms.txt`).
- `xmas402/Client/wwwroot/robots.txt` - crawl rules and pointers to `llms.txt` and the OpenAPI document.
- `xmas402/Client/wwwroot/index.html` - canonical URL, structured data (`WebAPI`/`WebSite` JSON-LD) and the
  `<noscript>` contract for agents without JavaScript.
- `xmas402/Client/Pages/Index.razor` - the visible "AI agent" section of the page.

## Conventions

- C# and markup in English; repository is `.NET 11`, nullable reference types and implicit usings enabled.
- Keep the retro 90s styling; new UI belongs in `Client/Pages` + `Client/wwwroot/css`.
- A `<script>` element inside a Razor component is never executed by Blazor. JavaScript lives in
  `Client/wwwroot/js` and is invoked through `IJSRuntime`.
- Do not commit build output, databases or local settings. Do not leave long running servers behind.
