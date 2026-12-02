// SentriPet website: the jelly pets (drawn from the app's own geometry), the scroll story and the download button.
(function () {
  "use strict";
  var NS = "http://www.w3.org/2000/svg";
  var reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  var INK = "#2B211E";
  var BODY = "M 14,66 C 4,66 0,58 0,48 C 0,20 18,0 40,0 C 62,0 80,20 80,48 C 80,58 76,66 66,66 Z";
  var uid = 0;
  var pets = [];

  function el(tag, attrs, parent) {
    var e = document.createElementNS(NS, tag);
    for (var k in attrs) e.setAttribute(k, attrs[k]);
    if (parent) parent.appendChild(e);
    return e;
  }

  function mix(hex, to, t) {
    var a = parseInt(hex.slice(1), 16), b = parseInt(to.slice(1), 16);
    var r = Math.round(((a >> 16) & 255) * (1 - t) + ((b >> 16) & 255) * t);
    var g = Math.round(((a >> 8) & 255) * (1 - t) + ((b >> 8) & 255) * t);
    var bl = Math.round((a & 255) * (1 - t) + (b & 255) * t);
    return "#" + ((1 << 24) | (r << 16) | (g << 8) | bl).toString(16).slice(1);
  }
  function lighten(hex, t) { return mix(hex, "#ffffff", t); }
  function darken(hex, t) { return mix(hex, "#000000", t); }

  // the mood follows the quota left, as in the app
  function moodFor(level) { return level >= 60 ? "great" : level >= 30 ? "good" : level >= 12 ? "worried" : level > 0.5 ? "critical" : "empty"; }

  function accessory(g, mascot, color, dark) {
    var stroke = { stroke: dark, "stroke-width": 2, "stroke-linejoin": "round" };
    if (mascot === "sparkle") {
      el("path", Object.assign({ d: "M40,-17 L43,-9 L51,-6 L43,-3 L40,5 L37,-3 L29,-6 L37,-9 Z", fill: "#FFD166" }, { stroke: "#E09F00", "stroke-width": 1.2 }), g);
    } else if (mascot === "prompt") {
      el("rect", Object.assign({ x: 29, y: -16, width: 22, height: 15, rx: 3, fill: "#1e2533" }, stroke), g);
      el("path", { d: "M33,-11 L36,-8.5 L33,-6 M38,-5.5 L43,-5.5", stroke: "#6EF2A6", "stroke-width": 1.6, fill: "none", "stroke-linecap": "round" }, g);
    } else if (mascot === "goggles") {
      el("rect", { x: 2, y: 13, width: 76, height: 5, rx: 2.5, fill: dark }, g);
      el("circle", Object.assign({ cx: 28, cy: 15, r: 7, fill: lighten(color, 0.55) }, stroke), g);
      el("circle", Object.assign({ cx: 52, cy: 15, r: 7, fill: lighten(color, 0.55) }, stroke), g);
    } else if (mascot === "antenna") {
      el("path", { d: "M40,1 L40,-12", stroke: dark, "stroke-width": 2.2, "stroke-linecap": "round" }, g);
      el("circle", Object.assign({ cx: 40, cy: -15, r: 4.5, fill: lighten(color, 0.35) }, stroke), g);
    } else if (mascot === "cat") {
      el("path", Object.assign({ d: "M13,14 L17,-6 L31,5 Z", fill: color }, stroke), g);
      el("path", Object.assign({ d: "M67,14 L63,-6 L49,5 Z", fill: color }, stroke), g);
    } else if (mascot === "llama") {
      el("ellipse", Object.assign({ cx: 24, cy: -2, rx: 5.5, ry: 12, fill: color, transform: "rotate(-18 24 -2)" }, stroke), g);
      el("ellipse", Object.assign({ cx: 56, cy: -2, rx: 5.5, ry: 12, fill: color, transform: "rotate(18 56 -2)" }, stroke), g);
    }
  }

  function makePet(host, color, mascot) {
    var id = "p" + (++uid);
    var dark = darken(color, 0.42);
    var svg = el("svg", { viewBox: "-18 -30 116 108", class: "pet", role: "img", "aria-hidden": "true" });
    var defs = el("defs", {}, svg);
    el("path", { d: BODY, id: id + "b" }, el("clipPath", { id: id + "c" }, defs));
    var base = el("linearGradient", { id: id + "g1", x1: 0, y1: 0, x2: 0, y2: 1 }, defs);
    el("stop", { offset: 0, "stop-color": lighten(color, 0.9) }, base);
    el("stop", { offset: 1, "stop-color": lighten(color, 0.74) }, base);
    var liq = el("linearGradient", { id: id + "g2", x1: 0, y1: 0, x2: 0, y2: 1 }, defs);
    el("stop", { offset: 0, "stop-color": lighten(color, 0.3) }, liq);
    el("stop", { offset: 0.6, "stop-color": color }, liq);
    el("stop", { offset: 1, "stop-color": darken(color, 0.12) }, liq);

    el("ellipse", { cx: 40, cy: 70, rx: 31, ry: 4.5, fill: "rgba(0,0,0,0.32)" }, svg);
    var wobble = el("g", { class: "wobble" }, svg);
    accessory(wobble, mascot, color, dark);
    el("path", { d: BODY, fill: "url(#" + id + "g1)" }, wobble);
    var inner = el("g", { "clip-path": "url(#" + id + "c)" }, wobble);
    var liquid = el("path", { fill: "url(#" + id + "g2)" }, inner);
    var surface = el("path", { fill: "none", stroke: "rgba(255,255,255,0.6)", "stroke-width": 1.6 }, inner);
    el("ellipse", { cx: 21, cy: 17.5, rx: 10, ry: 4.5, fill: "rgba(255,255,255,0.7)", transform: "rotate(-28 21 17.5)" }, wobble);
    el("ellipse", { cx: 33.5, cy: 10.5, rx: 2.5, ry: 2, fill: "rgba(255,255,255,0.75)" }, wobble);
    el("path", { d: BODY, fill: "none", stroke: dark, "stroke-width": 2.4, "stroke-linejoin": "round" }, wobble);

    var blush = el("g", {}, wobble);
    el("ellipse", { cx: 17, cy: 43, rx: 5.5, ry: 2.75, fill: "rgba(255,111,145,0.42)" }, blush);
    el("ellipse", { cx: 63, cy: 43, rx: 5.5, ry: 2.75, fill: "rgba(255,111,145,0.42)" }, blush);

    var open = el("g", { class: "eyes-open" }, wobble);
    var look = el("g", {}, open);
    [27, 53].forEach(function (cx) {
      el("ellipse", { cx: cx, cy: 33, rx: 4.3, ry: 5.3, fill: INK }, look);
      el("ellipse", { cx: cx - 1.6, cy: 30.6, rx: 1.6, ry: 1.7, fill: "#fff" }, look);
      el("circle", { cx: cx + 1.8, cy: 35.2, r: 0.8, fill: "rgba(255,255,255,0.8)" }, look);
    });
    var line = { fill: "none", stroke: INK, "stroke-width": 2.2, "stroke-linecap": "round" };
    var happy = el("g", { class: "eyes-happy" }, wobble);
    el("path", Object.assign({ d: "M 22,34.5 Q 27,28.5 32,34.5" }, line), happy);
    el("path", Object.assign({ d: "M 48,34.5 Q 53,28.5 58,34.5" }, line), happy);
    var sleep = el("g", { class: "eyes-sleep" }, wobble);
    el("path", Object.assign({ d: "M 22,32 Q 27,37 32,32" }, line), sleep);
    el("path", Object.assign({ d: "M 48,32 Q 53,37 58,32" }, line), sleep);
    var brows = el("g", { class: "brows" }, wobble);
    el("path", Object.assign({ d: "M 20.5,24.5 L 30,21.5" }, line, { "stroke-width": 1.9 }), brows);
    el("path", Object.assign({ d: "M 50,21.5 L 59.5,24.5" }, line, { "stroke-width": 1.9 }), brows);
    var smile = el("path", Object.assign({ class: "mouth-smile", d: "M 35.5,43 Q 40,47.5 44.5,43" }, line, { "stroke-width": 1.8 }), wobble);
    var mouthO = el("ellipse", { class: "mouth-o", cx: 40, cy: 45, rx: 2.2, ry: 2.7, fill: INK }, wobble);
    var wave = el("path", Object.assign({ class: "mouth-wave", d: "M 34,45 q 1.5,-2 3,0 t 3,0 t 3,0 t 3,0" }, line, { "stroke-width": 1.7 }), wobble);
    var sweat = el("path", { class: "sweat", d: "M 0,0 C 3,5 5,8 5,10.5 A 5,5 0 0 1 -5,10.5 C -5,8 -3,5 0,0 Z", transform: "translate(72 12)", fill: "#9fd8ff", stroke: "#3B82C4", "stroke-width": 1 }, wobble);

    var zzz = el("g", { class: "zzz" }, svg);
    [[70, -2, 9], [78, -11, 12], [87, -22, 15]].forEach(function (z) {
      var t = el("text", { x: z[0], y: z[1], "font-size": z[2], "font-weight": 700, fill: "#8b9cf0", "font-family": "system-ui, sans-serif" }, zzz);
      t.textContent = "z";
    });
    var alarm = el("g", { class: "alarm" }, svg);
    el("circle", { cx: -4, cy: 20, r: 9, fill: "#fff7ed", stroke: "#ef4444", "stroke-width": 2.2 }, alarm);
    el("path", { d: "M -4,14.5 L -4,20 L -0.5,22", stroke: INK, "stroke-width": 1.6, fill: "none", "stroke-linecap": "round" }, alarm);
    el("path", { d: "M -12,12 L -9,9.5 M 4,12 L 1,9.5", stroke: "#ef4444", "stroke-width": 2.2, "stroke-linecap": "round" }, alarm);
    var bang = el("text", { x: 84, y: 6, "font-size": 22, "font-weight": 900, fill: "#ef4444", "font-family": "system-ui, sans-serif", class: "alarm" }, svg);
    bang.textContent = "!";
    var spark = el("g", { class: "spark" }, svg);
    [[-6, 0], [86, 4], [-2, 52], [84, 50]].forEach(function (p) {
      el("path", { d: "M0,-6 L1.6,-1.6 L6,0 L1.6,1.6 L0,6 L-1.6,1.6 L-6,0 L-1.6,-1.6 Z", transform: "translate(" + p[0] + " " + p[1] + ")", fill: "#FFD166", stroke: "#E09F00", "stroke-width": 0.8 }, spark);
    });

    host.appendChild(svg);

    var pet = {
      svg: svg, level: 100, target: 100, phase: Math.random() * 6, visible: true, mood: null,
      setLevel: function (v, instant) { pet.target = Math.max(0, Math.min(100, v)); if (instant || reduced) { pet.level = pet.target; draw(); } },
      setMood: function (m) {
        if (m === pet.mood) return;
        pet.mood = m;
        var eyes = m === "great" ? "happy" : m === "empty" ? "sleep" : "open";
        toggle(open, eyes === "open"); toggle(happy, eyes === "happy"); toggle(sleep, eyes === "sleep");
        toggle(brows, m === "worried" || m === "critical" || m === "alarm");
        toggle(smile, m === "great" || m === "good");
        toggle(mouthO, m === "worried" || m === "empty" || m === "alarm");
        toggle(wave, m === "critical");
        toggle(sweat, m === "critical" || m === "alarm");
        toggle(zzz, m === "empty");
        toggle(blush, m !== "empty");
        toggle(alarm, m === "alarm"); toggle(bang, m === "alarm");
        alarm.classList.toggle("ring", m === "alarm");
      },
      lookAt: function (x, y) {
        var r = svg.getBoundingClientRect();
        if (!r.width) return;
        var dx = x - (r.left + r.width / 2), dy = y - (r.top + r.height * 0.45);
        var d = Math.sqrt(dx * dx + dy * dy) || 1, k = Math.min(1, d / 260);
        look.setAttribute("transform", "translate(" + (dx / d * 1.8 * k).toFixed(2) + " " + (dy / d * 1.5 * k).toFixed(2) + ")");
      },
      hop: function () {
        if (reduced) return;
        svg.classList.remove("hop"); void svg.getBoundingClientRect(); svg.classList.add("hop");
      },
      sparkle: function () {
        toggle(spark, true);
        setTimeout(function () { toggle(spark, false); }, reduced ? 1200 : 900);
      },
      blink: function () {
        if (reduced || pet.mood === "great" || pet.mood === "empty") return;
        open.setAttribute("transform", "translate(0 33) scale(1 0.12) translate(0 -33)");
        setTimeout(function () { open.removeAttribute("transform"); }, 120);
      }
    };
    function toggle(node, on) { node.classList.toggle("off", !on); }
    toggle(spark, false);

    // the liquid inside: its level is the quota left, its surface a slow wave
    function draw() {
      var y = 66 - pet.level / 100 * 62, a = reduced ? 1 : 1.5, pts = [];
      for (var x = -2; x <= 82; x += 4) pts.push(x + "," + (y + a * Math.sin(x / 80 * Math.PI * 3 + pet.phase)).toFixed(2));
      var top = "M " + pts.join(" L ");
      liquid.setAttribute("d", top + " L 82,72 L -2,72 Z");
      surface.setAttribute("d", top);
      surface.style.opacity = pet.level > 1 && pet.level < 99 ? 1 : 0;
    }
    pet.draw = draw;
    pet.setMood("great");
    draw();
    pets.push(pet);
    if ("IntersectionObserver" in window)
      new IntersectionObserver(function (es) { pet.visible = es[0].isIntersecting; }).observe(svg);
    return pet;
  }

  // one loop for all pets: the waves, and levels easing to their targets (paused when hidden or off screen)
  var last = 0;
  function tick(t) {
    var dt = Math.min(0.05, (t - last) / 1000 || 0);
    last = t;
    pets.forEach(function (p) {
      if (!p.visible) return;
      var moved = false;
      if (Math.abs(p.target - p.level) > 0.05) { p.level += (p.target - p.level) * Math.min(1, dt * 4); moved = true; }
      if (!reduced) { p.phase += dt * 2.2; moved = true; }
      if (moved) p.draw();
    });
    requestAnimationFrame(tick);
  }
  requestAnimationFrame(tick);

  if (!reduced)
    (function blinkLoop() {
      pets.forEach(function (p) { if (p.visible && Math.random() < 0.35) p.blink(); });
      setTimeout(blinkLoop, 1600 + Math.random() * 2200);
    })();

  window.addEventListener("pointermove", function (e) {
    pets.forEach(function (p) { if (p.visible) p.lookAt(e.clientX, e.clientY); });
  }, { passive: true });

  // ---------------------------------------------------------------- hero and lineup pets
  document.querySelectorAll("[data-pet]").forEach(function (host) {
    var p = makePet(host, host.getAttribute("data-color") || "#45d1a0", host.getAttribute("data-mascot") || "sparkle");
    var level = parseFloat(host.getAttribute("data-level") || "100");
    p.setLevel(level, true);
    p.setMood(moodFor(level));
    var target = host.closest("figure") || host;
    target.addEventListener("pointerenter", function () { p.hop(); });
    target.addEventListener("click", function () { p.hop(); });
  });

  // ---------------------------------------------------------------- the backdrop follows the section in view
  // (in the story, the pet's mood: warm while it's happy, red when it sweats, night blue while it sleeps)
  var toned = Array.prototype.slice.call(document.querySelectorAll("[data-tone]"));
  var storyMood = "great", toneQueued = false;
  function tone() {
    toneQueued = false;
    var mid = window.innerHeight / 2, t = "hero";
    toned.forEach(function (s) { var r = s.getBoundingClientRect(); if (r.top <= mid && r.bottom > mid) t = s.getAttribute("data-tone"); });
    if (t === "story") t = "mood-" + storyMood;
    if (document.documentElement.getAttribute("data-tone") !== t) document.documentElement.setAttribute("data-tone", t);
  }
  if (toned.length) {
    window.addEventListener("scroll", function () { if (!toneQueued) { toneQueued = true; requestAnimationFrame(tone); } }, { passive: true });
    tone();
  }

  // ---------------------------------------------------------------- the story: a day with your quota
  var stage = document.querySelector(".stage");
  if (stage) {
    var sp = makePet(stage.querySelector(".stage-pet"), stage.getAttribute("data-color") || "#45d1a0", stage.getAttribute("data-mascot") || "sparkle");
    var clock = stage.querySelector(".clock");
    var five = stage.querySelector(".bar.five"), week = stage.querySelector(".bar.week");
    var reset = stage.querySelector(".reset");
    var format = stage.querySelector(".plate").getAttribute("data-format") || "{n}%";
    var steps = Array.prototype.slice.call(document.querySelectorAll(".step"));
    function setBar(bar, v) {
      bar.querySelector(".fill").style.width = v + "%";
      bar.querySelector("b").textContent = format.replace("{n}", Math.round(v));
      bar.classList.toggle("low", v < 12);
      bar.classList.toggle("warn", v >= 12 && v < 30);
    }
    function show(step) {
      steps.forEach(function (s) { s.classList.toggle("active", s === step); });
      var f = parseFloat(step.getAttribute("data-five")), w = parseFloat(step.getAttribute("data-week"));
      clock.textContent = step.querySelector("time").textContent;
      setBar(five, f);
      setBar(week, w);
      reset.textContent = step.getAttribute("data-reset") || "";
      sp.setLevel(f);
      storyMood = step.getAttribute("data-mood") || moodFor(f);
      sp.setMood(storyMood);
      if (toned.length) tone();
      if (step.hasAttribute("data-sparkle")) { sp.sparkle(); sp.hop(); }
      if (step.getAttribute("data-mood") === "alarm") sp.hop();
    }
    // the step whose top has passed the middle of the window (also when a fast scroll skips over one)
    var current = null, queued = false;
    function pick() {
      queued = false;
      var mid = window.innerHeight * 0.55, best = steps[0];
      steps.forEach(function (s) { if (s.getBoundingClientRect().top < mid) best = s; });
      if (best !== current) { current = best; show(best); }
    }
    window.addEventListener("scroll", function () { if (!queued) { queued = true; requestAnimationFrame(pick); } }, { passive: true });
    window.addEventListener("resize", pick);
    pick();
    sp.setLevel(parseFloat(current.getAttribute("data-five")), true);
  }

  // ---------------------------------------------------------------- the star button: stars twinkle around it while hovered
  document.querySelectorAll(".btn.stars").forEach(function (b) {
    var spots = [[-8, -10], [18, -16], [52, -14], [86, -12], [104, 30], [78, 108], [40, 112], [6, 104], [-12, 44]];
    function on() {
      if (b.querySelector(".twinkle")) return;
      spots.forEach(function (p, i) {
        var s = document.createElement("span");
        s.className = "twinkle";
        s.setAttribute("aria-hidden", "true");
        s.textContent = i % 3 === 1 ? "★" : "✦";
        s.style.left = p[0] + "%";
        s.style.top = p[1] + "%";
        s.style.fontSize = (9 + (i * 5) % 9) + "px";
        s.style.animationDelay = ((i * 0.17) % 1.1).toFixed(2) + "s";
        b.appendChild(s);
      });
    }
    function off() { b.querySelectorAll(".twinkle").forEach(function (s) { s.remove(); }); }
    b.addEventListener("pointerenter", on);
    b.addEventListener("pointerleave", off);
    b.addEventListener("focus", on);
    b.addEventListener("blur", off);
  });

  // ---------------------------------------------------------------- commands: a click copies the whole command
  var dl = document.querySelector(".downloads");
  if (dl && navigator.clipboard) {
    dl.querySelectorAll(".cmd code").forEach(function (c) {
      var full = c.textContent;
      c.setAttribute("title", (dl.getAttribute("data-copy") || "Click to copy") + String.fromCharCode(10) + full);
      c.setAttribute("tabindex", "0");
      function copy() {
        navigator.clipboard.writeText(full).then(function () {
          c.classList.add("copied");
          c.textContent = dl.getAttribute("data-copied") || "Copied";
          setTimeout(function () { c.classList.remove("copied"); c.textContent = full; }, 1300);
        });
      }
      c.addEventListener("click", copy);
      c.addEventListener("keydown", function (e) { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); copy(); } });
    });
  }

  // ---------------------------------------------------------------- the download button follows the visitor's system
  var btn = document.getElementById("dl-main");
  if (btn) {
    var ua = navigator.userAgent || "";
    var platform = (navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || "";
    var os = /Mac/i.test(platform) || /Mac OS X/.test(ua) ? "mac" : /Linux/i.test(platform) && !/Android/i.test(ua) ? "linux" : "win";
    if (/iPhone|iPad|Android/i.test(ua)) os = "mobile";
    var href = btn.getAttribute("data-" + os), label = btn.getAttribute("data-label-" + os);
    if (href) btn.setAttribute("href", href);
    if (label) btn.querySelector("span").textContent = label;
  }
})();
