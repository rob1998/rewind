import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
const source = readFileSync(new URL("../src/Web/artwork.js", import.meta.url));
const { fetchArt, renderArt } = await import("data:text/javascript;base64," + source.toString("base64"));
const cards = [];
const host = { style: {}, replaceChildren: () => cards.length = 0, append: el => cards.push(el) };
globalThis.document = { querySelector: () => host, createElement: () => ({ style: {} }) };
globalThis.window = { innerWidth: 1000 };
globalThis.Image = class { naturalWidth = 2; naturalHeight = 3; async decode() {} };
URL.createObjectURL = id => "blob:" + id;
globalThis.fetch = async path => {
  const id = path.split("/")[2];
  return { ok: id !== "2", headers: new Headers({"content-type":"image/jpeg"}), blob: async () => id };
};
const data = { favorites: [{title:"Crash", id:"1"}], firstPosterId:"2", lastPosterId:"3",
  monthlyPosterIds:["4"], actors:[{title:"Drama", posterIds:["5"]}] };
await fetchArt(data, {});
for (const id of ["2", undefined]) {
  renderArt(data, [{title:"Crash", id}], 0);
  assert.equal(cards.length, 1);
  assert.equal(cards[0].textContent, "Crash");
  assert.equal(host.style.backgroundImage, "none");
}
for (const [item,id] of [[{title:"Last",id:"3"},3],[{title:"Month",id:"4"},4],[data.actors[0],5]]) {
  renderArt(data, [item], 0);
  assert.equal(cards.length, 1);
  assert.equal(cards[0].style.backgroundImage, 'url("blob:' + id + '")');
}
renderArt(data, [], 0);
assert.equal(cards[0].style.backgroundImage, 'url("blob:1")');

const stats = readFileSync(new URL("../src/Web/stats.js", import.meta.url), "utf8")
  .replace('import { studioImage } from "./artwork.js";', 'const studioImage = id => globalThis.testImages?.get(id);');
const { renderStats } = await import("data:text/javascript;base64," + Buffer.from(stats).toString("base64"));
document.createElement = () => ({
  style: {}, children: [], classList: { add() {} },
  append(node) { this.children.push(node); }
});
document.querySelectorAll = () => [];
host.replaceChildren = node => { host.current = node; };
const sample = { episodes: 663, movies: 84, minutes: 18398, streak: 19, streakEnd: "2026-01-19",
  hours: Array(24).fill(0), genres: [{title:"Drama", minutes:15931}], studios: [{title:"NBC"}] };
sample.hours[21] = 134;
function chart(label) {
  assert.equal(renderStats(sample, label, 21), true);
  return host.current.children;
}
assert.equal(chart("Your viewing mix")[1].textContent, "89%");
assert.equal(chart("Watch time").filter(x => x.className.includes("sweep")).length, 2);
for (let hour = 0; hour < 24; hour++) {
  renderStats(sample, "Prime time", hour);
  const items = host.current.children;
  assert.equal(items.find(x => x.className === "hand hour").style.rotate, hour % 12 * 30 + "deg");
  assert.equal(items.find(x => x.className === "meridiem").textContent, hour < 12 ? "AM" : "PM");
}
sample.busiestDay = {date:"2026-06-28"};
assert.equal(chart("Most active day").find(x => x.className === "date best").textContent, 28);
assert.equal(chart("Longest streak")[0].children.length, 19);
assert.equal(chart("Your taste")[1].textContent, "Drama");
assert.equal(chart("Behind the scenes")[0].textContent, "NBC");
assert.equal(chart("Across the server").length, 0);
assert.equal(renderStats(sample, "Your rhythm", 21), false);

const { studioImage, clearArt } = await import("data:text/javascript;base64," + source.toString("base64"));
const guid = "abcdef1234567890abcdef1234567890";
const calls = [];
globalThis.Image = class {
  naturalWidth = 640; naturalHeight = 360;
  async decode() { if (this.src === "blob:13/Logo") throw Error("corrupt"); }
};
globalThis.fetch = async path => {
  const [, , id, , type] = path.split("?")[0].split("/");
  calls.push(id + "/" + type);
  if (id === "12" && type === "Logo") throw Error("offline");
  const valid = ["11/Logo", "12/Thumb", "13/Logo", "13/Primary", guid + "/Thumb"].includes(id + "/" + type);
  return { ok: valid || id === "14", headers: new Headers({"content-type":valid ? "image/png" : "text/html"}), blob: async () => id + "/" + type };
};
clearArt();
await fetchArt({}, {});
await fetchArt({studios:[{title:"No ID"}, {id:""}]}, {});
assert.equal(calls.length, 0);
await fetchArt({studios:["11","12","13","14",guid].map(id => ({id}))}, {});
assert.equal(studioImage("11"), "blob:11/Logo");
assert.equal(studioImage("12"), "blob:12/Thumb");
assert.equal(studioImage("13"), "blob:13/Primary");
assert.equal(studioImage("14"), undefined);
assert.equal(studioImage(guid), "blob:" + guid + "/Thumb");
assert.deepEqual(calls.filter(x=>x.startsWith("11/")), ["11/Logo"]);
assert.deepEqual(calls.filter(x=>x.startsWith("13/")), ["13/Logo","13/Thumb","13/Primary"]);
clearArt();
assert.equal(studioImage("11"), undefined);

globalThis.testImages = new Map([["1","blob:a"],["2","blob:b"],["3","blob:c"]]);
sample.studios = [
  { title:"A", posterIds:["1","3"] },
  { title:"B", posterIds:["2"] },
  { title:"C", posterIds:["2"] },
  { title:"D", posterIds:["missing","1"] },
  { title:"E", posterIds:["3"] }
];
const leaders = chart("Behind the scenes");
assert.deepEqual(leaders.map(x => x.textContent), ["A","B / C","E"]);
assert.deepEqual(leaders.map(x => x.style.backgroundImage), ['url("blob:a")','url("blob:b")','url("blob:c")']);
