import { studioImage } from "./artwork.js";

const lime = "#d4ff42", purple = "#ae92ff";
const shortDate = date => date.toLocaleDateString("en", { month: "short", day: "numeric" });

export function renderStats(d, label, hour) {
  const host = document.querySelector("#art");
  const box = document.createElement("div");
  box.className = "stat";
  function add(name, text = "") {
    const node = document.createElement("div");
    node.className = name;
    node.textContent = text;
    box.append(node);
    return node;
  }
  function ring(index, fraction, color, track = "#ffffff15") {
    const node = add("orbit");
    node.style.inset = index * 5 + "%";
    node.style.background = `conic-gradient(${color} ${fraction * 100}%, ${track} 0)`;
  }
  function spoke(angle, height, color) {
    const arm = add("arm");
    arm.style.rotate = angle + "deg";
    const tick = document.createElement("i");
    tick.style.height = height + "%";
    tick.style.width = "1%";
    tick.style.background = color;
    arm.append(tick);
  }
  switch (label) {
    case "Your taste": {
      const genres = d.genres.slice(0, 5);
      const palette = [lime, purple, "#ff899c", "#60e8dc", "#ffb54a"];
      genres.forEach((g, i) => {
        ring(i, g.minutes / Math.max(1, genres[0].minutes), palette[i]);
        document.querySelectorAll("main li")[i]?.style.setProperty("--genre", palette[i]);
      });
      add("caption", genres[0].title);
      break;
    }
    case "Behind the scenes": {
      const studios = d.studios.slice(0, 5);
      const logos = studios.map(s => studioImage(s.id)).filter(Boolean);
      if (logos.length) {
        box.classList.add("studios");
        for (const logo of logos.slice(0, 3))
          add("studio").style.backgroundImage = 'url("' + logo + '")';
        break;
      }
      // RankCredits orders this viewer's contributing titles by watch time.
      // Never substitute a runner-up if the leader has no artwork.
      const leaders = new Map();
      for (const studio of studios) {
        const image = studioImage(studio.posterIds?.[0]);
        if (!image) continue;
        if (!leaders.has(image)) leaders.set(image, []);
        leaders.get(image).push(studio.title);
      }
      if (!leaders.size) {
        box.classList.add("studios");
        for (const studio of studios.slice(0, 3)) add("studio", studio.title);
        break;
      }
      box.classList.add("leaders");
      document.querySelector("main p").textContent =
        "Ranked by watch time. Each poster shows your most-watched title for the studio below it.";
      for (const [image, names] of [...leaders].slice(0, 3)) {
        const card = add("leader", names.join(" / "));
        card.style.backgroundImage = 'url("' + image + '")';
      }
      break;
    }
    case "Your viewing mix": {
      const share = d.episodes / Math.max(1, d.episodes + d.movies);
      ring(0, share, lime, purple);
      add("value", Math.round(100 * Math.max(share, 1 - share)) + "%");
      add("unit", share >= .5 ? "Episodes" : "Movies").style.color = share >= .5 ? lime : purple;
      break;
    }
    case "Across the server":
      box.classList.add("rays");
      break;
    case "Watch time":
    case "Prime time": {
      const prime = label === "Prime time";
      for (let i = 0; i < 60; i++) {
        spoke(i * 6, i % 5 ? 2 : 5, i % 5 ? "#ae92ff77" : purple);
      }
      if (prime) {
        for (let i = 1; i <= 12; i++) {
          const number = add("dial", i);
          const angle = i * Math.PI / 6;
          number.style.left = 50 + 39 * Math.sin(angle) + "%";
          number.style.top = 50 - 39 * Math.cos(angle) + "%";
          if (i === (hour % 12 || 12)) number.style.color = lime;
        }
        add("meridiem", hour < 12 ? "AM" : "PM").style.left =
          hour % 12 >= 1 && hour % 12 <= 5 ? "30%" : "70%";
      }
      add(prime ? "hand minute" : "hand minute sweep");
      add(prime ? "hand hour" : "hand hour sweep").style.rotate =
        (prime ? hour % 12 * 30 : 120) + "deg";
      add("pin");
      break;
    }
    case "Most active day": {
      const date = new Date(d.busiestDay.date + "T12:00:00");
      const year = date.getFullYear(), month = date.getMonth();
      const first = (new Date(year, month, 1).getDay() + 6) % 7;
      const length = new Date(year, month + 1, 0).getDate();
      box.classList.add("calendar");
      add("month", date.toLocaleDateString("en", {month:"long", year:"numeric"}));
      for (const letter of "MTWTFSS") add("weekday", letter);
      for (let i = 1; i <= length; i++) {
        const cell = add(i === date.getDate() ? "date best" : "date", i);
        if (i === 1) cell.style.gridColumnStart = first + 1;
      }
      break;
    }
    case "Longest streak": {
      const grid = add("days");
      const count = Math.min(366, d.streak);
      grid.style.gridTemplateColumns = `repeat(${Math.ceil(Math.sqrt(count))},1fr)`;
      for (let i = 0; i < count; i++) grid.append(document.createElement("i"));
      if (d.streakEnd) {
        const end = new Date(d.streakEnd + "T12:00:00");
        const start = new Date(end);
        start.setDate(start.getDate() - count + 1);
        add("note", count === 1 ? shortDate(end) : shortDate(start) + " – " + shortDate(end));
      }
      break;
    }
    default: return false;
  }
  host.style.backgroundImage = "none";
  host.replaceChildren(box);
  return true;
}
