"use strict";
// Key images as SVG (144 × 144, Stream Deck scales them for the 72 px keys). Everything is drawn here instead of
// using the key title, so state colours and progress bars fit together; users can still add their own title.
// Colours are written as rgb(): a "#" would start the fragment of the data: URL.

const COLORS = {
  background: "rgb(0,0,0)", // keys have no fill of their own (transparent shows black); used for the gap in the logo
  text: "rgb(242,242,242)",
  muted: "rgb(138,145,153)",
  accent: "rgb(45,212,191)",
  ok: "rgb(61,220,132)",
  warning: "rgb(255,193,7)",
  critical: "rgb(255,82,82)",
};
const FONT = "Segoe UI, Arial, sans-serif";

function escapeXml(text) {
  return String(text ?? "").replace(/[<>&"']/g, (c) => ({ "<": "&lt;", ">": "&gt;", "&": "&amp;", '"': "&quot;", "'": "&apos;" })[c]);
}

/** Font size so the text fits the key width; long texts are shortened with an ellipsis at the minimum size. */
function fit(text, maxSize, minSize = 16, width = 128) {
  const value = String(text ?? "");
  const size = Math.max(minSize, Math.min(maxSize, Math.floor(width / Math.max(1, value.length * 0.62))));
  const maxChars = Math.floor(width / (size * 0.62));
  return { text: value.length > maxChars ? value.slice(0, Math.max(1, maxChars - 1)) + "…" : value, size };
}

function textLine(text, y, maxSize, color, { weight = 600, minSize } = {}) {
  const f = fit(text, maxSize, minSize);
  return `<text x="72" y="${y}" text-anchor="middle" font-family="${FONT}" font-size="${f.size}" font-weight="${weight}" fill="${color}">${escapeXml(f.text)}</text>`;
}

function svg(body, border) {
  const frame = border ? `<rect x="4" y="4" width="136" height="136" rx="22" fill="none" stroke="${border}" stroke-width="6"/>` : "";
  const markup = `<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144">` +
    `${body}${frame}</svg>`;
  return "data:image/svg+xml;charset=utf8," + markup;
}

/** The Paddock logo: two stacked boxes, the front one with a title bar. */
function logo(x, y, scale, dim = false) {
  const o = dim ? 0.35 : 1;
  return `<g transform="translate(${x} ${y}) scale(${scale})" opacity="${o}">` +
    `<rect x="2" y="3" width="40" height="36" rx="9" fill="rgb(20,140,130)"/>` +
    `<rect x="15.5" y="17.5" width="50" height="47" rx="12.5" fill="${COLORS.background}"/>` +
    `<rect x="19" y="21" width="43" height="40" rx="9" fill="rgb(45,212,191)"/>` +
    `<path d="M19 32 V30 Q19 21 28 21 H53 Q62 21 62 30 V32 Z" fill="rgb(12,78,72)"/></g>`;
}

const offline = (label) => svg(logo(36, 18, 1.1, true) + textLine(label, 116, 22, COLORS.muted) + textLine("Paddock aus", 136, 15, COLORS.muted, { weight: 400 }));

function toggleKey(state) {
  if (!state) return offline("Ein/Aus");
  const hidden = state.hidden;
  const slash = hidden ? `<line x1="34" y1="94" x2="110" y2="20" stroke="${COLORS.critical}" stroke-width="8" stroke-linecap="round"/>` : "";
  return svg(logo(36, 16, 1.1, hidden) + slash + textLine(hidden ? "Ausgeblendet" : "Sichtbar", 124, 22, hidden ? COLORS.muted : COLORS.text));
}

function searchKey(state) {
  if (!state) return offline("Suche");
  const glass = `<circle cx="64" cy="56" r="28" fill="none" stroke="${COLORS.accent}" stroke-width="10"/>` +
    `<line x1="85" y1="77" x2="108" y2="100" stroke="${COLORS.accent}" stroke-width="12" stroke-linecap="round"/>`;
  return svg(glass + textLine("Suche", 132, 24, COLORS.text));
}

function profileKey(state, settings) {
  const name = settings.profile || "";
  const label = name || "Alle Paddocks";
  if (!state) return offline(label);
  const exists = !name || state.profiles.includes(name);
  const active = exists && (name ? state.profile === name : state.profile == null);
  return svg(
    textLine("Profil", 34, 20, COLORS.muted, { weight: 400 }) +
      textLine(exists ? label : `${label}?`, 86, 34, active ? COLORS.accent : exists ? COLORS.text : COLORS.warning, { minSize: 15 }) +
      (active ? textLine("aktiv", 122, 18, COLORS.accent, { weight: 400 }) : ""),
    active ? COLORS.accent : null);
}

function paddockKey(state, settings) {
  const paddock = state?.paddocks.find((f) => f.id === settings.paddock);
  const title = paddock?.title || settings.paddockTitle || "Paddock";
  if (!state) return offline(title);
  if (!paddock) return svg(textLine(title, 70, 26, COLORS.warning) + textLine("nicht gefunden", 104, 16, COLORS.muted, { weight: 400 }));
  const body = paddock.collapsed
    ? `<rect x="30" y="40" width="84" height="18" rx="6" fill="rgb(12,78,72)"/>`
    : `<rect x="30" y="26" width="84" height="64" rx="10" fill="rgb(45,212,191)"/><path d="M30 36 Q30 26 40 26 H104 Q114 26 114 36 V40 H30 Z" fill="rgb(12,78,72)"/>`;
  return svg(body + textLine(title, 122, 24, paddock.visible ? COLORS.text : COLORS.muted) +
    (paddock.collapsed ? textLine("eingeklappt", 82, 16, COLORS.muted, { weight: 400 }) : ""));
}

function levelColor(level) {
  return { ok: COLORS.ok, warning: COLORS.warning, critical: COLORS.critical }[level] ?? COLORS.text;
}

function valueKey(state, settings) {
  const value = state?.values.find((v) => v.id === settings.value);
  const label = value?.label || settings.valueLabel || "Wert";
  if (!state) return offline(label);
  if (!value) return svg(textLine(label, 60, 22, COLORS.muted) + textLine("–", 104, 40, COLORS.muted));
  const bar = typeof value.progress === "number"
    ? `<rect x="16" y="116" width="112" height="10" rx="5" fill="rgb(42,47,53)"/>` +
      `<rect x="16" y="116" width="${Math.round(112 * Math.min(1, Math.max(0, value.progress)))}" height="10" rx="5" fill="${value.level === "none" ? COLORS.accent : levelColor(value.level)}"/>`
    : "";
  const dot = value.level !== "none" ? `<circle cx="72" cy="${bar ? 104 : 120}" r="6" fill="${levelColor(value.level)}"/>` : "";
  return svg(textLine(label, 34, 20, COLORS.muted, { weight: 400 }) + textLine(value.text, 84, 40, levelColor(value.level), { minSize: 14 }) + (bar || dot));
}

module.exports = { toggleKey, searchKey, profileKey, paddockKey, valueKey, escapeXml, fit, COLORS };
