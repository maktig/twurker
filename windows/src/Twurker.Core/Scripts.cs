namespace Twurker.Core;

/// <summary>JavaScript the stream tabs run inside twitch.tv pages.</summary>
public static class Scripts
{
    /// <summary>Dismisses Twitch's mature-content gate. Clicks "Start Watching" and nothing
    /// else: the text fallback needs an exact match and skips anything inside chat.</summary>
    public const string StartWatching = """
        (function () {
          var host = location.hostname;
          if (host !== "twitch.tv" && !host.endsWith(".twitch.tv")) return;
          if (window.top !== window) return;
          function inChat(el) {
            return el.closest('.chat-shell, .chat-room, .stream-chat, [data-a-target="right-column-chat-bar"], [data-test-selector="chat-room-component-layout"]') !== null;
          }
          function findButton() {
            var b = document.querySelector('[data-a-target="content-classification-gate-overlay-start-watching-button"]')
              || document.querySelector('[data-a-target="player-overlay-mature-accept"]');
            if (b) return b;
            var all = document.querySelectorAll("button");
            for (var i = 0; i < all.length; i++) {
              if ((all[i].textContent || "").trim().toLowerCase() === "start watching" && !inChat(all[i])) return all[i];
            }
            return null;
          }
          function attempt() {
            var b = findButton();
            if (b) b.click();
          }
          setInterval(attempt, 2000);
        })();
        """;

    /// <summary>Runs before Twitch's player starts: the player reads its starting quality from this key.</summary>
    public static string QualityPreset(StreamQuality quality) => $$"""
        (function () {
          var host = location.hostname;
          if (host !== "twitch.tv" && !host.endsWith(".twitch.tv")) return;
          try { localStorage.setItem("video-quality", JSON.stringify({ default: "{{quality.StorageValue()}}" })); } catch (e) {}
        })();
        """;

    /// <summary>Switches a playing stream's quality through the player's own Settings > Quality
    /// menu, then closes the menu. For a resolution, picks the highest one at or below it (or the
    /// lowest offered, if all are higher). Retries while the player loads.</summary>
    public static string SwitchQuality(StreamQuality quality) => $$"""
        (function (target) {
          function q(s) { return document.querySelector(s); }
          function wait(ms) { return new Promise(function (r) { setTimeout(r, ms); }); }
          function height(label) { var m = /^(\d+)p/.exec(label); return m ? parseInt(m[1], 10) : null; }
          async function once() {
            var button = q('[data-a-target="player-settings-button"]');
            if (!button) return false;
            button.click();
            await wait(400);
            if (!q('[data-a-target="player-settings-submenu-quality-option"]')) {
              var item = q('[data-a-target="player-settings-menu-item-quality"]');
              if (!item) { button.click(); return false; }
              item.click();
              await wait(400);
            }
            var options = Array.prototype.slice.call(document.querySelectorAll('[data-a-target="player-settings-submenu-quality-option"]'));
            var pick = null;
            if (target === "auto") {
              pick = options.find(function (o) { return o.textContent.trim().toLowerCase() === "auto"; }) || null;
            } else {
              var want = parseInt(target, 10), bestH = -1, lowH = 1e9, low = null;
              options.forEach(function (o) {
                var h = height(o.textContent.trim());
                if (h === null) return;
                if (h <= want && h > bestH) { pick = o; bestH = h; }
                if (h < lowH) { low = o; lowH = h; }
              });
              pick = pick || low;
            }
            if (pick) { var input = pick.querySelector("input"); if (input && !input.checked) input.click(); }
            await wait(200);
            if (q('[data-a-target="player-settings-menu"]')) button.click();
            return pick !== null;
          }
          (async function () {
            for (var i = 0; i < 15; i++) {
              if (await once()) return;
              await wait(2000);
            }
          })();
        })("{{quality.StorageValue()}}");
        """;
}
