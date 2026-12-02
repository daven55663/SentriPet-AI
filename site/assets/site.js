// The main download button points at the package for the visitor's system (Windows by default).
(function () {
  var btn = document.getElementById("dl-main");
  if (!btn) return;
  var ua = navigator.userAgent || "";
  var platform = (navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || "";
  var os = /Mac/i.test(platform) || /Mac OS X/.test(ua) ? "mac" : /Linux/i.test(platform) && !/Android/i.test(ua) ? "linux" : "win";
  if (/iPhone|iPad|Android/i.test(ua)) os = "mobile";
  var href = btn.getAttribute("data-" + os);
  var label = btn.getAttribute("data-label-" + os);
  if (href) btn.setAttribute("href", href);
  if (label) btn.querySelector("span").textContent = label;
})();
