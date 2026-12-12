"use strict";

// Les quatre décors de l'appli, dessinés avec des traits. Version allégée de Controls/LivingScene.cs.
(() => {
  const CELL_W = 5, CELL_H = 7, PHOTO_COLS = 520, PHOTO_ROWS = 220;
  const FRAME_MS = 80;
  const canvas = document.getElementById("decor");
  const context = canvas.getContext("2d", { alpha: false });
  const still = matchMedia("(prefers-reduced-motion: reduce)");

  let kind = "grass", dark = true, time = 20, last = 0, photo = null, image = null, pixels = null;
  // Une rafale traverse le pré quand la page s'ouvre : le site bloqué a fait du vent.
  const SWEEP_START = 20.3, SWEEP_SECONDS = 2.4;
  let sweepFront = 0, sweepPower = 0;

  // ---------- bruit ----------

  const grid = new Float64Array(256 * 256);
  for (let i = 0, seed = 7; i < grid.length; i++) {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    grid[i] = seed / 4294967296;
  }

  function noise(x, y) {
    const xi = Math.floor(x), yi = Math.floor(y);
    let fx = x - xi, fy = y - yi;
    fx = fx * fx * (3 - 2 * fx);
    fy = fy * fy * (3 - 2 * fy);
    const a = xi & 255, b = (xi + 1) & 255, c = (yi & 255) * 256, d = ((yi + 1) & 255) * 256;
    const top = grid[c + a] + (grid[c + b] - grid[c + a]) * fx;
    const bottom = grid[d + a] + (grid[d + b] - grid[d + a]) * fx;
    return top + (bottom - top) * fy;
  }

  const fbm = (x, y) => 0.53 * noise(x, y) + 0.28 * noise(x * 2 + 17, y * 2 + 5) + 0.19 * noise(x * 4.1 + 3, y * 4.1 + 9);
  const ridge = (n) => 1 - Math.abs(2 * n - 1);
  const clamp = (v, min, max) => v < min ? min : v > max ? max : v;
  const smooth = (from, to, x) => { x = clamp((x - from) / (to - from), 0, 1); return x * x * (3 - 2 * x); };

  function hash(c, r) {
    let h = (Math.imul(c, 374761393) + Math.imul(r, 668265263)) >>> 0;
    h = Math.imul(h ^ (h >>> 13), 1274126177) >>> 0;
    return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
  }

  // ---------- couleurs et traits ----------

  /** 64 couleurs, de l'ombre à la lumière : [fond, trait], au format du canvas (ABGR). */
  function palette(back, stroke, stops) {
    const backs = new Uint32Array(64), strokes = new Uint32Array(64);
    const paint = (color, f) => {
      const channel = (shift) => Math.min(255, ((color >> shift) & 255) * f) | 0;
      return (0xFF000000 | channel(0) << 16 | channel(8) << 8 | channel(16)) >>> 0;
    };
    for (let i = 0; i < 64; i++) {
      const v = i / 63;
      let k = 0;
      while (k < stops.length - 2 && v > stops[k + 1][0]) k++;
      const f = (v - stops[k][0]) / (stops[k + 1][0] - stops[k][0]);
      const mix = (shift) => {
        const x = (stops[k][1] >> shift) & 255, y = (stops[k + 1][1] >> shift) & 255;
        return (x + (y - x) * f | 0) << shift;
      };
      const color = mix(16) | mix(8) | mix(0);
      backs[i] = paint(color, back);
      strokes[i] = paint(color, stroke);
    }
    return { backs, strokes };
  }

  const palettes = { // nuit, puis jour
    grass: [palette(0.5, 1.3, [[0, 0x060A04], [0.35, 0x1F3610], [0.65, 0x5C8420], [1, 0xCFE86A]]),
      palette(0.75, 1.15, [[0, 0x2F5120], [0.35, 0x5B8731], [0.65, 0x9BC04E], [1, 0xEDF8AE]])],
    water: [palette(0.7, 1.2, [[0, 0x031A26], [0.35, 0x0B4E63], [0.65, 0x2C96A0], [1, 0xD6FBF0]]),
      palette(0.8, 1.12, [[0, 0x1B6E86], [0.35, 0x3FA0AE], [0.65, 0x86CFCB], [1, 0xF4FFFA]])],
    clouds: [palette(0.8, 1.12, [[0, 0x0B1426], [0.35, 0x1C2C4A], [0.6, 0x3A4A68], [0.8, 0x8490AA], [1, 0xD2D9E6]]),
      palette(0.88, 1.07, [[0, 0x3D7FB8], [0.35, 0x79AFD6], [0.6, 0xC3D6E2], [0.8, 0xEDEFEF], [1, 0xFFFFFF]])],
    stars: [palette(0.8, 1.25, [[0, 0x04060F], [0.3, 0x121A3A], [0.55, 0x39345F], [0.8, 0x8E7BAA], [1, 0xFFF6E0]]),
      palette(0.88, 1.12, [[0, 0x46548C], [0.3, 0x6E6FA8], [0.55, 0xA58BB5], [0.8, 0xE0B8B8], [1, 0xFFFBEA]])]
  };

  /** 32 traits : 8 angles × 4 épaisseurs. */
  const glyphs = [];
  for (let a = 0; a < 8; a++) {
    const angle = a * Math.PI / 8;
    const nearest = [...Array(CELL_W * CELL_H).keys()].map((i) => {
      const x = i % CELL_W - 2, y = Math.floor(i / CELL_W) - 3;
      return [Math.abs(-x * Math.sin(angle) + y * Math.cos(angle)) + 0.04 * Math.hypot(x, y), i];
    }).sort((p, q) => p[0] - q[0]);
    for (const lit of [5, 7, 9, 12]) {
      const glyph = new Uint8Array(CELL_W * CELL_H);
      for (let n = 0; n < lit; n++) glyph[nearest[n][1]] = 1;
      glyphs.push(glyph);
    }
  }
  const starGlyphs = [0, 1, 2].map((size) => Uint8Array.from({ length: CELL_W * CELL_H },
    (_, i) => Math.abs(i % CELL_W - 2) + Math.abs(Math.floor(i / CELL_W) - 3) <= size ? 1 : 0));

  // ---------- les décors : [lumière 0..1, angle du trait, éclat d'étoile] ----------

  const cell = new Float64Array(3);

  /** L'herbe au repos est calculée une fois ; chaque image la penche dans le vent. */
  function bake() {
    const size = PHOTO_COLS * PHOTO_ROWS;
    const baked = { light: new Float32Array(size), angle: new Float32Array(size), phase: new Float32Array(size) };
    for (let r = 0, i = 0; r < PHOTO_ROWS; r++) {
      for (let c = 0; c < PHOTO_COLS; c++, i++) {
        const x = c * CELL_W, y = r * CELL_H;
        const hill = smooth(0.15, 0.72, 0.62 * noise(x / 330 + 3, y / 260 + 8) + 0.38 * noise(x / 130 + 20, y / 110));
        const angle = -Math.PI * 0.3 + (noise(x / 420 + 9, y / 340 + 5) - 0.5) * 1.7 + (noise(x / 110 + 40, y / 95) - 0.5) * 0.7;
        const dx = Math.cos(angle), dy = Math.sin(angle);
        let sum = 0, total = 0;
        for (let k = -9; k <= 9; k += 2) {
          const w = 1 - Math.abs(k) / 10;
          sum += w * noise((x + dx * k * 5) / 5, (y + dy * k * 5) / 5 + 70);
          total += w;
        }
        baked.light[i] = Math.min(1, (0.12 + 0.68 * hill) * (0.35 + 0.9 * smooth(0.33, 0.67, sum / total)));
        baked.angle[i] = angle;
        baked.phase[i] = noise(x / 90 + 60, y / 80 + 60);
      }
    }
    return baked;
  }

  const mirror = (i, length) => { i %= length * 2; return i < length ? i : length * 2 - 1 - i; };

  function grass(x, y, t, c, r) {
    const pc = mirror(c, PHOTO_COLS), pr = mirror(r, PHOTO_ROWS), i = pr * PHOTO_COLS + pc;
    const phase = photo.phase[i] * 6;
    const wave = Math.sin(x * 0.011 + y * 0.006 - t * 1.1 + phase);
    const ripple = Math.sin(x * 0.031 - y * 0.02 - t * 1.9 + phase * 2);
    let sway = 0.4 * wave + 0.18 * ripple;
    if (sweepPower > 0) {
      const d = (x - sweepFront) / 150;
      sway += sweepPower * Math.exp(-d * d);
    }
    const col = clamp(pc - sway * 3.2, 0, PHOTO_COLS - 1.001), row = clamp(pr - sway * 1.4, 0, PHOTO_ROWS - 1.001);
    const k = (row | 0) * PHOTO_COLS + (col | 0), fx = col - (col | 0), fy = row - (row | 0);
    const top = photo.light[k] * (1 - fx) + photo.light[k + 1] * fx;
    const bottom = k + PHOTO_COLS + 1 < photo.light.length
      ? photo.light[k + PHOTO_COLS] * (1 - fx) + photo.light[k + PHOTO_COLS + 1] * fx : top;
    cell[0] = (top * (1 - fy) + bottom * fy) * (1 + 0.28 * wave * (0.5 + 0.5 * ripple));
    cell[1] = photo.angle[i] + sway * 1.1;
    cell[2] = 0;
  }

  function water(x, y, t, width, height) {
    const near = 0.45 + 0.75 * y / height;
    const wx = x / near, wy = y / near;
    const bendX = noise(wx / 70 + t * 0.12, wy / 45) * 38, bendY = noise(wx / 80 + 9, wy / 50 - t * 0.1) * 26;
    const a = ridge(noise((wx + bendX) / 64 + t * 0.10, (wy + bendY) / 24 + t * 0.05));
    const b = ridge(noise((wx - bendX) / 46 - t * 0.13 + 30, (wy + bendY) / 19 + t * 0.07 + 11));
    const fromSun = x - width * 0.68;
    const glint = Math.exp(-fromSun * fromSun / 30000) * (0.35 + 0.65 * noise(wx / 16 - t * 0.9, wy / 6 + t * 0.6));
    cell[0] = clamp(0.1 + 0.42 * fbm(wx / 260 + t * 0.03, wy / 90) + 0.75 * Math.pow(a * b, 3.2) + 0.32 * glint * a, 0, 1);
    cell[1] = (a - b) * 1.1 + (noise(wx / 60 + t * 0.1, wy / 40) - 0.5) * 1.2;
    cell[2] = 0;
  }

  function clouds(x, y, t, width, height) {
    const cx = x + fbm(x / 240 + t * 0.01, y / 170) * 110 - t * 13, cy = y + fbm(x / 240 + 50, y / 170 + t * 0.008) * 70;
    const thick = fbm(cx / 260, cy / 150 + 4), towardSun = fbm((cx - 14) / 260, (cy - 16) / 150 + 4);
    const cover = smooth(0.42, 0.6, thick + 0.07 * (y / height - 0.4));
    const shade = clamp(0.7 + (thick - towardSun) * 6 - 0.5 * (thick - 0.55), 0, 1);
    cell[0] = clamp((0.04 + 0.24 * y / height) * (1 - cover) + cover * (0.36 + 0.62 * shade), 0, 1);
    cell[1] = (noise(x / 150 + 20, y / 110) - 0.5) * 3.2;
    cell[2] = 0;
  }

  function stars(x, y, t, width, height, c, r) {
    const across = (x - width * 0.5) * 0.5 + (y - height * 0.5) * 0.87 + (fbm(x / 150, y / 150) - 0.5) * 190;
    const way = Math.exp(-across * across / 16000) * (0.3 + fbm(x / 110 + 7, y / 90));
    const dust = smooth(0.5, 0.68, fbm(x / 85 + 40, y / 70 + 3)) * Math.exp(-across * across / 3800);
    const chance = hash(c, r);
    cell[0] = clamp(0.06 + 0.1 * y / height + 0.75 * way * (1 - 0.75 * dust), 0, 1);
    cell[1] = (noise(x / 170, y / 150) - 0.5) * 3;
    cell[2] = 0;
    if (chance > 0.968 - 0.03 * way) {
      const size = hash(c + 911, r + 377);
      cell[2] = (0.3 + 0.65 * size * size) * (0.72 + 0.28 * Math.sin(t * (1 + 3 * size) + chance * 900));
    }
  }

  // ---------- dessin ----------

  function draw() {
    const width = innerWidth, height = innerHeight;
    if (!width || !height) return;
    if (!image || image.width !== width || image.height !== height) {
      canvas.width = width;
      canvas.height = height;
      image = context.createImageData(width, height);
      pixels = new Uint32Array(image.data.buffer);
    }
    if (kind === "grass") photo ??= bake();

    const sweep = (time - SWEEP_START) / SWEEP_SECONDS;
    sweepPower = sweep > 0 && sweep < 1 ? 1.3 * Math.sin(Math.PI * sweep) : 0;
    sweepFront = (sweep * 1.5 - 0.25) * width; // part du bord gauche, sort par le droit

    const { backs, strokes } = palettes[kind][dark ? 0 : 1];
    const cols = Math.ceil(width / CELL_W), rows = Math.ceil(height / CELL_H);
    for (let r = 0; r < rows; r++) {
      const maxY = Math.min(CELL_H, height - r * CELL_H);
      for (let c = 0; c < cols; c++) {
        const x = c * CELL_W, y = r * CELL_H;
        if (kind === "grass") grass(x, y, time, c, r);
        else if (kind === "water") water(x, y, time, width, height);
        else if (kind === "clouds") clouds(x, y, time, width, height);
        else stars(x, y, time, width, height, c, r);

        const [light, direction, star] = cell;
        const back = backs[clamp(light * 63 | 0, 0, 63)];
        const stroke = strokes[clamp((light + star) * 63 | 0, 0, 63)];
        const glyph = star > 0
          ? starGlyphs[star > 0.6 ? 2 : star > 0.4 ? 1 : 0]
          : glyphs[(Math.round(direction / Math.PI * 8) & 7) * 4 + clamp(light * 4.5 | 0, 0, 3)];
        const maxX = Math.min(CELL_W, width - x);
        for (let py = 0; py < maxY; py++) {
          const offset = (y + py) * width + x, line = py * CELL_W;
          for (let px = 0; px < maxX; px++) pixels[offset + px] = glyph[line + px] ? stroke : back;
        }
      }
    }
    context.putImageData(image, 0, 0);
  }

  function frame(now) {
    if (!still.matches) {
      requestAnimationFrame(frame); // s'arrête tout seul quand l'onglet est caché
      if (now - last < FRAME_MS) return;
      time += Math.min(0.25, (now - last) / 1000);
      last = now;
      draw();
    }
  }

  window.setScene = (nextKind, nextDark) => {
    kind = Object.hasOwn(palettes, nextKind) ? nextKind : "grass";
    dark = nextDark;
    draw();
  };
  addEventListener("resize", draw);
  still.addEventListener("change", () => requestAnimationFrame(frame));
  requestAnimationFrame(frame);
})();
