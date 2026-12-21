const urls = new Map();
export function clearArt() {
  for (const url of urls.values()) URL.revokeObjectURL(url);
  urls.clear();
}
function entries(d) {
  return [
    d.favorites,
    d.topMovies,
    d.topShows,
    d.top,

    [d.repeat, d.fastestLibrary, d.fastestPremiere],
  ]
    .flat()
    .filter((x) => x?.title);
}
export async function fetchArt(d, options) {
  const width = Math.min(
    1200,
    Math.max(
      550,
      Math.ceil(window.innerWidth * 0.48 * (window.devicePixelRatio || 1)),
    ),
  );
  const studios = new Set((d.studios || []).slice(0, 5).map(x => String(x.id)));
  const primary = new Set(
    [...entries(d), ...(d.actors || []),
      ...(d.studios || []).slice(0, 5).map(s => ({ id: s.posterIds?.[0] })), ...Array.from(studios, id => ({ id })),
      ...[d.firstPosterId, d.lastPosterId, ...(d.monthlyPosterIds || [])].map(id => ({ id }))]
      .map((x) => String(x?.id))
      .filter((id) => /^(?:\d+|[a-f0-9]{32}|[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12})$/i.test(id)),
  );
  // Give each category a first choice before requesting secondary posters.
  const groups = d.actors || [];
  const related = new Set();
  for (let index = 0; index < 3 && related.size < 15; index++) {
    for (const group of groups) {
      const id = String(group?.posterIds?.[index]);
      if (/^(?:\d+|[a-f0-9]{32}|[a-f0-9]{8}(?:-[a-f0-9]{4}){3}-[a-f0-9]{12})$/i.test(id) && !primary.has(id)) related.add(id);
      if (related.size === 15) break;
    }
  }
  const ids = [...primary, ...related].slice(0, 56);
  const signal = AbortSignal.timeout(12000);
  async function worker() {
    while (ids.length && !signal.aborted) {
      const id = ids.shift();
      const types = studios.has(id) ? ["Logo", "Thumb", "Primary"] : ["Primary"];
      for (const type of types) {
        if (signal.aborted) break;
        try {
          const res = await fetch(
            `../Items/${id}/Images/${type}?MaxWidth=${width}&Quality=94`,
            { ...options, signal },
          );
          if (
            res.ok &&
            /^image\/(jpeg|webp|png)/.test(res.headers.get("content-type"))
          ) {
            const url = URL.createObjectURL(await res.blob());
            const image = new Image();
            image.src = url;
            try {
              await image.decode();
              if (!studios.has(id) && image.naturalWidth >= image.naturalHeight) throw Error();
              urls.set(id, url);
              break;
            } catch {
              URL.revokeObjectURL(url);
            }
          }
        } catch {}
      }
    }
  }
  await Promise.all(Array.from({ length: 4 }, worker));
}
export function renderArt(d, focus, i, count = 3) {
  const limit = Number.isInteger(count) ? Math.min(5, Math.max(1, count)) : 3;
  const host = document.querySelector("#art");
  const pool = entries(d);
  const src = (x) =>
    urls.get(String(x.id));
  const cards = pool.filter((x) => src(x));
  const start = cards.length ? (i * 2) % cards.length : 0;
  const unique = new Map();
  function add(url, title) {
    if (url && unique.size < limit && !unique.has(url))
      unique.set(url, { url, title });
  }
  for (const x of focus) {
    if (!x?.title) continue;
    // A named slide must never borrow another title's artwork.
    // Older snapshots without IDs use a title card until regenerated.
    const direct = x.posterIds && !d.actors?.includes(x) ? null : src(x);
    const related = (x.posterIds || []).map((id) => urls.get(String(id)));
    const url = direct || related.find((u) => u && !unique.has(u));
    if (url) add(url, x.title);
    else if (unique.size < limit) unique.set(x, { title: x.title });
  }
  if (!focus.length) {
    for (const x of [...cards.slice(start), ...cards.slice(0, start)])
      add(src(x), x.title);
    if (!unique.size) {
      for (const x of pool.slice(0, limit)) unique.set(x, { title: x.title });
    }
  }
  host.replaceChildren();
  const items = [...unique.values()];
  host.style.backgroundImage = items[0]?.url
    ? 'url("' + items[0].url + '")'
    : "none";
  items.forEach(({ url, title }, j) => {
    const el = document.createElement("div");
    el.className = "poster";
    if (url) el.style.backgroundImage = 'url("' + url + '")';
    else el.textContent = title;
    host.append(el);
  });
}

export const studioImage = id => urls.get(String(id));
