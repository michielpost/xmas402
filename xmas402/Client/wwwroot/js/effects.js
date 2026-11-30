// Decorative effects for the xmas402 landing page.
// A <script> block inside a Razor component is never executed by Blazor, so the effects live here and are
// started through JS interop from Index.razor.
window.xmas402Effects = (function () {
    const giftColors = ['red', 'blue', 'purple', 'magenta', 'orange', 'cyan'];
    const lightColors = ['r', 'b', 'y'];
    let started = false;
    let snowTimer = null;

    function setupEasterEgg() {
        // Delegated on the document: the handler keeps working when Blazor re-renders the tree, and it does
        // not silently do nothing when it is attached before the tree exists.
        document.addEventListener('click', (e) => {
            const tree = document.getElementById('interactiveTree');
            const pixel = e.target && e.target.closest ? e.target.closest('.pixel') : null;

            if (!tree || !pixel || !tree.contains(pixel)) {
                return;
            }

            // The star keeps its own twinkle and an existing ball stays as it is.
            if (pixel.classList.contains('s') || pixel.classList.contains('l')) {
                return;
            }

            // Same markup as the three balls in the tree: a round pixel that blinks in one of the light colors.
            pixel.classList.remove('g', 'w');
            pixel.classList.add('l');
            pixel.classList.add(lightColors[Math.floor(Math.random() * lightColors.length)]);
        });
    }

    function addGift() {
        const pile = document.getElementById('presentsPile');
        if (!pile) {
            return;
        }

        const gift = document.createElement('div');
        gift.className = 'pixel-gift';
        gift.style.backgroundColor = giftColors[Math.floor(Math.random() * giftColors.length)];
        pile.appendChild(gift);
    }

    function startSnow() {
        if (snowTimer !== null) {
            return;
        }

        snowTimer = setInterval(() => {
            // Cap the number of flakes so a long-lived tab cannot slow down the page.
            if (document.querySelectorAll('.snowflake').length > 80) {
                return;
            }

            const snowflake = document.createElement('div');
            snowflake.textContent = '.';
            snowflake.className = 'snowflake';
            snowflake.style.left = Math.random() * window.innerWidth + 'px';
            snowflake.style.opacity = Math.random();
            snowflake.style.fontSize = (Math.random() * 20 + 10) + 'px';

            // Roughly 100px/s like the original interval-based fall, with a little variation per flake.
            const duration = (window.innerHeight / 100) * (0.8 + Math.random() * 0.5);
            snowflake.style.animationDuration = duration + 's';
            document.body.appendChild(snowflake);

            window.setTimeout(() => snowflake.remove(), duration * 1000 + 500);
        }, 200);
    }

    return {
        start: function () {
            if (started) {
                return;
            }

            started = true;
            setupEasterEgg();
            startSnow();
        },
        addGift: addGift
    };
})();
