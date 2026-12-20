import { renderArt, fetchArt, clearArt } from "./artwork.js";
const $ = (s) => document.querySelector(s),
  main = $("main"),
  welcome = $("#welcome");
const icons = {
  back: "M20 12H4m7-7-7 7 7 7",
  next: "M4 12h16m-7-7 7 7-7 7",
  enter: "M9 4H4v5m11-5h5v5M4 15v5h5m6 0h5v-5",
  exit: "M4 9h5V4m6 0v5h5M4 15h5v5m6 0v-5h5",
  pause: "M8.5 5.5v13m7-13v13",
  play: "M7 4.5 19 12 7 19.5Z",
  replay: "M4 10a8 8 0 1 1 1.4 7M4 4v6h6",
};
function icon(name) {
  return (
    '<svg aria-hidden="true" viewBox="0 0 24 24" class="icon ' +
    name +
    '"><path d="' +
    icons[name] +
    '"/></svg>'
  );
}
$("#back").innerHTML = icon("back");
$("#next").innerHTML = icon("next");
function fullscreenIcon() {
  const active = !!document.fullscreenElement;
  $("#full").innerHTML = icon(active ? "exit" : "enter");
  $("#full").setAttribute(
    "aria-label",
    active ? "Exit fullscreen" : "Enter fullscreen",
  );
}
document.addEventListener("fullscreenchange", fullscreenIcon);
fullscreenIcon();
let countFrame;
const jellyfin = $('meta[name="rewind-platform"]').content === "Jellyfin";
const platform = jellyfin ? "Jellyfin" : "Emby";
$("#welcome small").textContent = platform + " • Rewind";
$('label[for=username]').textContent = platform + " username";
$("#login .cta").textContent = "Sign in to " + platform + " →";
let data = null,
  index = 0,
  paused = matchMedia("(prefers-reduced-motion: reduce)").matches;
const fmt = (n) => n.toLocaleString("en-US");
function safe(text) {
  const el = document.createElement("span");
  el.textContent = text;
  return el.innerHTML;
}
const peak = (a) => a.indexOf(Math.max(...a));
function show(i) {
  cancelAnimationFrame(countFrame);
  if (!data) {
    if (i !== 0) return;
    document.body.dataset.scene = "intro";
    main.replaceChildren();
    main.hidden = true;
    welcome.hidden = false;
    $("#load").hidden = true;
    $("footer").style.visibility = "hidden";
    $("nav").replaceChildren();
    $("#num").textContent = "";

    $("#art").style.backgroundImage = "none";
    $("#art").innerHTML = '<div class="poster ticket">REWIND</div><div class="poster ticket"></div><div class="poster ticket"></div>';
    return;
  }
  welcome.hidden = true;
  main.hidden = false;
  $("#load").hidden = false;
  $("footer").style.visibility = "visible";
  if (i < 0) return;
  const { name, year, minutes, days, streak, plays, top, months, hours } = data;
  const hour = peak(hours),
    month = peak(months),
    monthName = new Date(2020, month).toLocaleString("en", { month: "long" });
  const clock = (hour % 12 || 12) + (hour < 12 ? " AM" : " PM");
  const slides = [
    [
      platform + " • " + year,
      "Your year<br>in motion<em>.</em>",
      safe(name) + ", your replay is ready.",
    ],
    [
      "Watch time",
      "<em>" + fmt(minutes) + "</em><br>minutes.",
      fmt(plays) +
        " plays. That’s about " +
        (minutes / 1440).toFixed(1) +
        " days of screen time.",
    ],
    [
      "Most watched",
      safe(top[0].title),
      fmt(top[0].minutes) +
        " minutes across " +
        top[0].plays +
        " play" +
        (top[0].plays === 1 ? "" : "s") +
        ".",
    ],
    [
      "Your rhythm",
      monthName + "<br>took the lead.",
      fmt(months[month]) + " minutes in your biggest month.",
      '<div class="chart">' +
        months
          .map(
            (m, j) =>
              '<div title="' +
              m +
              ' minutes"><span>' +
              "JFMAMJJASOND"[j] +
              "</span></div>",
          )
          .join("") +
        "</div>",
    ],
    [
      "Prime time",
      "<em>" + clock + "</em><br>showtime.",
      hours[hour] +
        " plays started between " +
        clock +
        " and " +
        (hour % 12 || 12) +
        ":59 " +
        (hour < 12 ? "AM" : "PM") +
        ".",
    ],
    [
      "Longest streak",
      "<em>" +
        streak +
        "</em> day" +
        (streak === 1 ? "" : "s") +
        "<br>in a row.",
      "You watched on " + days + " different days in " + year + ".",
    ],
    [
      safe(name) + " • " + year,
      "That’s a wrap<em>.</em>",
      fmt(minutes) + " minutes • " + plays + " plays • " + days + " days",
      "<ol>" +
        top
          .map(
            (x) =>
              "<li><b>" + fmt(x.minutes) + " min</b>" + safe(x.title) + "</li>",
          )
          .join("") +
        "</ol>",
    ],
  ];
  const f = data.favorites?.length ? data.favorites : top;
  const winner = f[0];
  const quiz = f.length > 1 && winner.minutes > f[1].minutes;
  const stories = [];
  if (data.first)
    stories.push([
      "Opening scene",
      safe(data.first),
      "Your first recorded play of " + year + ".",
    ]);
  if (quiz) {
    const choices = f
      .slice(0, 3)
      .sort((a, b) => a.title.localeCompare(b.title));
    stories.push([
      "Pop quiz",
      "Which one<br>took the crown?",
      "Guess your number one by watch time.",
      choices
        .map(
          (x) =>
            '<button class="guess" data-win="' +
            (x === winner) +
            '">' +
            safe(x.title) +
            "</button>",
        )
        .join(""),
    ]);
  }
  stories.push([
    "Most watched",
    safe(winner.title),
    fmt(winner.minutes) +
      " minutes across " +
      winner.plays +
      " viewing " +
      (winner.plays === 1 ? "session." : "sessions."),
  ]);
  if (data.unique)
    stories.push([
      "Your viewing mix",
      data.episodes > data.movies
        ? "Episode after<br>episode."
        : data.movies > data.episodes
          ? "Movie nights."
          : "A double bill.",
      fmt(data.unique) +
        " distinct titles. " +
        fmt(data.episodes) +
        " episode sessions and " +
        fmt(data.movies) +
        " movie sessions.",
      '<div class="mix"><div></div></div>',
    ]);
  if (data.repeat)
    stories.push([
      "Most starts",
      safe(data.repeat.title),
      data.repeat.plays +
        " sessions added up to " +
        fmt(data.repeat.minutes) +
        " minutes. That includes resumes.",
    ]);
  const collections = [
    ["topMovies", "Movie night", "Your films", "By time watched."],
    [
      "topShows",
      "Series marathon",
      "Your shows",
      "By distinct episodes started.",
    ],
    [
      "actors",
      "On screen",
      "Your cast",
      "Each film or series counts once per credited actor.",
    ],
    [
      "genres",
      "Your taste",
      "Top genres",
      "A title can count toward several genres.",
    ],
    [
      "studios",
      "Behind the scenes",
      "Top studios",
      "By watch time across credited titles.",
    ],
  ];
  const highlights = [];
  for (const [key, label, heading, detail] of collections) {
    const list = data[key]?.slice(0, 5);
    if (!list?.length) continue;
    highlights.push([
      label,
      heading,
      detail,
      "<ol>" +
        list
          .map(
            (x) =>
              "<li><b>" +
              (key === "actors" && Number.isSafeInteger(x.titles)
                ? fmt(x.titles) + (x.titles === 1 ? " title" : " titles")
                : key === "topShows"
                  ? fmt(x.episodes) + " eps"
                  : fmt(x.minutes) + " min") +
              "</b>" +
              safe(x.title) +
              "</li>",
          )
          .join("") +
        "</ol>",
      list.filter((x) => x.id || key === "topMovies" || key === "topShows"),
    ]);
  }
  stories.splice(
    stories.findIndex((x) => x[0] === "Most watched") + 1,
    0,
    ...highlights,
  );
  const premiere = data.fastestPremiere,
    added = data.fastestLibrary,
    busy = data.busiestDay;
  if (premiere)
    stories.push([
      "Quickest after release",
      safe(premiere.title),
      premiere.days === 0
        ? "You pressed play on release day."
        : "You pressed play " + fmt(premiere.days) + " days after release.",
      "",
      [premiere],
    ]);
  if (added)
    stories.push([
      "Quickest after library date",
      safe(added.title),
      "You pressed play " +
        fmt(added.minutes) +
        " minutes after the recorded library date.",
      "",
      [added],
    ]);
  if (busy)
    stories.push([
      "Most active day",
      new Date(busy.date + "T12:00:00").toLocaleDateString("en", {
        month: "long",
        day: "numeric",
      }),
      fmt(busy.minutes) + " minutes across " + fmt(busy.plays) + " sessions.",
    ]);
  const c = data.comparison;
  if (c && Number.isSafeInteger(c.rank) && c.rank >= 1)
    stories.push([
      "Across the server",
      "<em>#" + c.rank + "</em>",
      c.tied
        ? "You shared this spot for movie and episode watch time."
        : "Your rank by time spent watching movies and episodes.",
    ]);
  slides.splice(2, 1);
  slides.splice(1, 0, ...stories);
  if (data.monthlyWinners) {
    const chart = slides.find((x) => x[0] === "Your rhythm");
    chart[2] =
      safe(data.monthlyWinners[month] || "") +
      " led with the most watch time that month. Select a month to explore.";
    chart[3] = chart[3].replaceAll(
      "<div title=",
      '<div role="button" tabindex="0" title=',
    );
  }
  if (data.last && data.last !== data.first)
    slides.splice(-1, 0, [
      "Latest scene",
      safe(data.last),
      "Your most recent play recorded in " + year + ".",
    ]);
  const end = slides.length - 1;
  if (i > end) return;
  index = i;
  slides[end][3] =
    "<ol>" +
    f
      .map(
        (x) =>
          "<li><b>" + fmt(x.minutes) + " min</b>" + safe(x.title) + "</li>",
      )
      .join("") +
    "</ol>";
  const pad = (n) => String(n).padStart(2, "0");
  const [label, title, copy, extra = ""] = slides[i];
  const scene =
    i === end
      ? "finale"
      : {
          "Opening scene": "feature",
          "Most watched": "winner",
          "Pop quiz": "quiz",
          "Movie night": "shelf",
          "Series marathon": "reverse",
          "On screen": "shelf",
          "Behind the scenes": "reverse",
          "Most starts": "feature",
          "Quickest after release": "feature",
          "Quickest after library date": "reverse",
          "Across the server": "rank",
          "Watch time": "counter",
          "Your rhythm": "reverse",
          "Prime time": "feature",
          "Longest streak": "counter",
          "Latest scene": "feature",
        }[label] || "deck";
  document.body.dataset.scene = scene;
  const episode = title.match(/^(.+?) - (s[0-9]+e[0-9]+) - (.+)$/i);
  const displayTitle = episode
    ? episode[1] +
      '<span class="episode">' +
      episode[2].toUpperCase() +
      " · " +
      episode[3] +
      "</span>"
    : title;
  main.innerHTML =
    "<small>" +
    label +
    '</small><h1 class="' +
    (i > 0 ? "compact" : "") +
    '">' +
    displayTitle +
    "</h1><p>" +
    copy +
    "</p>" +
    extra +
    '<button class="cta">' +
    (i === 0 ? "Start replay" : i === end ? "Replay again" : "Continue") +
    icon(i === end ? "replay" : "next") +
    "</button>";
  main.querySelectorAll(".chart > div").forEach((el, j) => {
    el.style.height = Math.max(1, months[j] / Math.max(1, months[month]) * 100) + "%";
    if (j === month) el.style.background = "var(--accent)";
  });
  const mix = main.querySelector(".mix > div");
  if (mix) mix.style.width = (100 * data.episodes) / Math.max(1, plays) + "%";
  $("main .cta").onclick = () => show((i + 1) % slides.length);
  $("#num").textContent = pad(i + 1) + " / " + pad(slides.length);
  const guesses = main.querySelectorAll(".guess");
  if (guesses.length) {
    $(".cta").innerHTML = "Reveal answer" + icon("next");
    guesses.forEach(
      (btn) =>
        (btn.onclick = () => {
          guesses.forEach((b) => (b.disabled = true));
          main.querySelector("p").textContent =
            (btn.dataset.win === "true" ? "You got it! " : "The winner was ") +
            winner.title +
            " • " +
            fmt(winner.minutes) +
            " minutes.";
          if (!paused)
            main.querySelector("p").animate([{ opacity: 0 }, { opacity: 1 }], {
              delay: 580,
              duration: 250,
              fill: "backwards",
            });
          $(".cta").innerHTML = "Continue" + icon("next");
        }),
    );
  }
  main.querySelectorAll(".chart [role=button]").forEach((el, j) => {
    const month = new Date(2020, j).toLocaleString("en", { month: "long" });
    el.setAttribute("aria-label", month);
    el.onclick = () => {
      main.querySelector("p").textContent =
        month +
        " • " +
        fmt(months[j]) +
        " min total • " +
        (data.monthlyWinners[j] || "No plays");
    };
    el.onkeydown = (e) => {
      if (e.key === "Enter" || e.key === " ") {
        e.preventDefault();
        el.click();
      }
    };
  });
  $("nav").innerHTML = slides
    .map(
      (_, j) =>
        '<button aria-label="Chapter ' +
        (j + 1) +
        '" class="' +
        (j <= i ? "on" : "") +
        '"></button>',
    )
    .join("");
  Array.from($("nav").children).forEach(
    (el, j) => (el.onclick = () => show(j)),
  );
  $("#back").disabled = !i;
  $("#next").disabled = i === end;
  if (!paused) {
    const suspense = scene === "winner" || scene === "rank";
    const rows = [...main.querySelectorAll("li")];
    rows.forEach((row, n) =>
      row.animate(
        [
          { opacity: 0, transform: "translateX(-22px)" },
          { opacity: 1, transform: "none" },
        ],
        {
          duration: 420,
          delay: 260 + (rows.length - n - 1) * 155,
          fill: "backwards",
          easing: "ease-out",
        },
      ),
    );
    if (scene === "counter") {
      const num = main.querySelector("h1 em"),
        value = label === "Watch time" ? minutes : streak;
      const start = performance.now();
      const tick = (time) => {
        const progress = paused
          ? 1
          : Math.min(1, Math.max(0, (time - start) / 1250));
        num.textContent = fmt(Math.round(value * (1 - (1 - progress) ** 3)));
        if (progress < 1) countFrame = requestAnimationFrame(tick);
      };
      countFrame = requestAnimationFrame(tick);
    }
    Array.from(main.children).forEach((el, j) =>
      el.animate(
        [
          { opacity: 0, transform: "translateY(38px) rotate(2deg)" },
          { opacity: 1, transform: "none" },
        ],
        {
          duration: 620,
          delay: j * 65 + (suspense && j > 0 ? 720 : 0),
          easing: "cubic-bezier(.15,.8,.2,1)",
          fill: "backwards",
        },
      ),
    );
    document.querySelectorAll(".chart div").forEach((el, j) =>
      el.animate([{ transform: "scaleY(0)" }, { transform: "scaleY(1)" }], {
        duration: 550,
        delay: 180 + j * 45,
        fill: "backwards",
      }),
    );
  }
  const focus =
    slides[i][4] ||
    {
      "Opening scene": [{ title: data.first }],
      "Latest scene": [{ title: data.last }],
      "Most watched": [winner],
      "Most starts": [data.repeat],
      "Your rhythm": [{ title: data.monthlyWinners?.[month] }],
    }[label] ||
    [];
  renderArt(
    data,
    scene === "finale" ? f : focus,
    i,
    ["shelf", "finale"].includes(scene) ? 5 : scene === "rank" ? 2 : 3,
  );
  if (!paused && ["winner", "rank"].includes(scene)) {
    main.querySelector("h1").animate(
      [
        { filter: "blur(18px)", scale: ".72" },
        { filter: "blur(0)", scale: "1" },
      ],
      {
        delay: 740,
        duration: 540,
        easing: "cubic-bezier(.15,.9,.28,1.15)",
        fill: "backwards",
      },
    );
  }
}
$("#next").onclick = () => show(index + 1);
$("#back").onclick = () => show(index - 1);
function motion() {
  document.body.classList.toggle("paused", paused);
  $("#motion").innerHTML = icon(paused ? "play" : "pause");
  $("#motion").setAttribute(
    "aria-label",
    paused ? "Resume motion" : "Pause motion",
  );
}
motion();
$("#motion").onclick = () => {
  paused = !paused;
  motion();
  if (paused) main.getAnimations({ subtree: true }).forEach((a) => a.finish());
};
$("#full").onclick = () =>
  document.fullscreenElement
    ? document.exitFullscreen()
    : document.documentElement.requestFullscreen();
document.onkeydown = (e) => {
  if (!welcome.hidden) return;
  if (e.key === "ArrowRight") show(index + 1);
  if (e.key === "ArrowLeft") show(index - 1);
};
let x;
document.ontouchstart = (e) => (x = e.touches[0].clientX);
document.ontouchend = (e) => {
  const delta = x - e.changedTouches[0].clientX;
  if (welcome.hidden && Math.abs(delta) > 65) show(index + Math.sign(delta));
};
function accept(d) {
  const valid = (n) => Number.isSafeInteger(n) && n >= 0;
  if (
    typeof d.name !== "string" ||
    !Array.isArray(d.months) ||
    d.months.length !== 12 ||
    !Array.isArray(d.hours) ||
    d.hours.length !== 24 ||
    ![
      d.year,
      d.minutes,
      d.days,
      d.streak,
      d.plays,
      ...d.months,
      ...d.hours,
    ].every(valid) ||
    !Array.isArray(d.top) ||
    !d.top.length ||
    !d.top.every(
      (t) => typeof t.title === "string" && valid(t.minutes) && valid(t.plays),
    )
  )
    throw Error("Invalid recap");
  const entry = (t) =>
    t && typeof t.title === "string" && valid(t.minutes) && valid(t.plays);
  if (
    (d.favorites &&
      (!Array.isArray(d.favorites) || !d.favorites.every(entry))) ||
    (d.repeat && !entry(d.repeat)) ||
    (d.unique && ![d.unique, d.movies, d.episodes].every(valid)) ||
    (d.monthlyWinners &&
      (!Array.isArray(d.monthlyWinners) ||
        d.monthlyWinners.length !== 12 ||
        !d.monthlyWinners.every((x) => x === null || typeof x === "string"))) ||
    [d.first, d.last].some((x) => x != null && typeof x !== "string")
  )
    throw Error("Invalid recap");
  for (const key of ["actors", "studios", "genres", "topMovies", "topShows"]) {
    if (
      d[key] &&
      (!Array.isArray(d[key]) ||
        !d[key].every(
          (x) =>
            typeof x.title === "string" &&
            valid(x.minutes) &&
            (key !== "topShows" || valid(x.episodes)),
        ))
    )
      throw Error("Invalid ranking");
  }
  if (
    (d.fastestLibrary && !valid(d.fastestLibrary.minutes)) ||
    (d.fastestPremiere && !valid(d.fastestPremiere.days)) ||
    (d.busiestDay &&
      (!valid(d.busiestDay.minutes) || !valid(d.busiestDay.plays)))
  )
    throw Error("Invalid stats");
  data = d;
  show(0);
}
show(0);
{
  const load = $("#load"),
    form = $("form"),
    status = $("[role=alert]"),
    submit = $("form .cta");
  let generation = 0,
    endSession = null;
  window.addEventListener("pagehide", () => endSession?.());
  load.onclick = () => {
    generation++;
    clearArt();
    form.reset();
    status.textContent = "";
    data = null;
    show(0);
  };
  form.elements.password.addEventListener("keydown", (event) => {
    if (
      event.key !== "Enter" ||
      event.isComposing ||
      event.keyCode === 229 ||
      event.defaultPrevented ||
      event.altKey ||
      event.ctrlKey ||
      event.metaKey
    )
      return;
    event.preventDefault();
    if (event.repeat || submit.disabled || welcome.hidden) return;
    if (typeof form.requestSubmit === "function") form.requestSubmit(submit);
    else submit.click();
  });
  form.onsubmit = async (e) => {
    e.preventDefault();
    if (submit.disabled || welcome.hidden) return;
    if (
      !isSecureContext ||
      (location.protocol !== "https:" &&
        !["localhost", "127.0.0.1"].includes(location.hostname))
    ) {
      status.textContent = "Open Rewind over HTTPS to sign in.";
      return;
    }
    const current = ++generation;
    submit.disabled = true;
    status.textContent = "Signing in…";
    const headers = {
      Authorization:
        (jellyfin ? "MediaBrowser" : "Emby") + ' Client="Rewind", Device="Browser", DeviceId="' +
        crypto.randomUUID() +
        '", Version="1.0.0"',
    };
    const options = { cache: "no-store", redirect: "error", headers };
    try {
      const res = await fetch("../Users/AuthenticateByName", {
        ...options,
        method: "POST",
        headers: { ...headers, "Content-Type": "application/json" },
        body: JSON.stringify({
          Username: form.elements.username.value,
          Pw: form.elements.password.value,
        }),
      });
      if (!res.ok) throw Error();
      const { AccessToken } = await res.json();
      if (!AccessToken) throw Error();
      if (jellyfin) headers.Authorization += ', Token="' + AccessToken + '"';
      else headers["X-Emby-Token"] = AccessToken;
      form.elements.password.value = "";
      let pending;
      endSession = () =>
        (pending ??= fetch("../Sessions/Logout", {
          ...options,
          method: "POST",
          keepalive: true,
        }).then(
          (res) => res.ok,
          () => false,
        ));
      if (current !== generation) return;
      status.textContent = "Loading your recap…";
      const response = await fetch(
        "./recap?request=" + crypto.randomUUID(),
        options,
      );
      if (!response.ok) throw Error();
      const recap = await response.json();
      if (recap.empty === true && Number.isInteger(recap.year)) {
        status.textContent =
          "No movie or episode playback was recorded for your account in the " +
          recap.year +
          " snapshot.";
        return;
      }
      if (current === generation) {
        status.textContent = "Gathering your posters…";
        await fetchArt(recap, options);
        if (current !== generation) {
          clearArt();
          return;
        }
        accept(recap);
        load.textContent = "Close recap";
        status.textContent = "";
        form.reset();
      }
    } catch {
      clearArt();
      status.textContent = endSession
        ? "No readable recap for this account."
        : "Could not sign in to " + platform + ".";
    } finally {
      form.elements.password.value = "";
      if (endSession) {
        const ok = await endSession();
        endSession = null;
        if (!ok)
          alert(platform + " could not confirm logout. Check your active devices.");
      }
      submit.disabled = false;
    }
  };
  window.addEventListener("pagehide", () => {
    load.click();
  });
}
