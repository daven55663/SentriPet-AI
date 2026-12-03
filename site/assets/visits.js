// The visitor total in the footer, from GoatCounter's public counter (one number for the whole site, nothing about any
// visitor). pages.yml loads this only when the site counts page views; the spot stays hidden when the counter is off
// (GoatCounter's "Allow adding visitor counts on your website" setting) or cannot be reached.
(function () {
  "use strict";
  var gc = document.querySelector("script[data-goatcounter]");
  var spots = document.querySelectorAll("[data-visits]");
  if (!gc || !spots.length || !window.fetch) return;
  var url = gc.getAttribute("data-goatcounter").replace(/\/count$/, "/counter/TOTAL.json");
  fetch(url)
    .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
    .then(function (d) {
      var n = parseInt(String(d.count).replace(/\D/g, ""), 10);   // "1,234" or "1 234", as set in GoatCounter
      if (!(n > 0)) return;
      var text = n.toLocaleString(document.documentElement.lang || "en");
      Array.prototype.forEach.call(spots, function (s) {
        var t = s.querySelector("[data-n]");
        if (t) t.textContent = text;
        s.hidden = false;
      });
    })
    .catch(function () {});
})();
