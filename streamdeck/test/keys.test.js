"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const keys = require("../io.github.smaxxup.paddock.sdPlugin/bin/keys");
const { pipeName } = require("../io.github.smaxxup.paddock.sdPlugin/bin/paddock-link");

const state = {
  version: "0.3.5",
  hidden: false,
  profile: "Arbeit",
  profiles: ["Arbeit", "Gaming"],
  paddocks: [{ id: "f1", title: "Downloads", kind: "Folder", collapsed: true, visible: true }],
  values: [
    { id: "w1/$.data.cpu", paddock: "Proxmox", label: "CPU", text: "93 %", level: "critical", progress: null },
    { id: "w2/progress", paddock: "Bambu Lab", label: "Fortschritt", text: "64 %", level: "none", progress: 0.64 },
  ],
};

const decode = (image) => {
  assert.match(image, /^data:image\/svg\+xml;charset=utf8,<svg /);
  assert.doesNotMatch(image, /#/, "a # would cut the data: URL");
  return image.slice(image.indexOf(",") + 1);
};

test("every key renders online and offline", () => {
  for (const [name, settings] of [["toggleKey"], ["searchKey"], ["profileKey", { profile: "Gaming" }], ["paddockKey", { paddock: "f1" }], ["valueKey", { value: "w1/$.data.cpu" }]]) {
    decode(keys[name](state, settings ?? {}));
    assert.match(decode(keys[name](null, settings ?? {})), /Paddock aus/);
  }
});

test("active profile is highlighted, unknown one marked", () => {
  assert.match(decode(keys.profileKey(state, { profile: "Arbeit" })), /aktiv/);
  assert.doesNotMatch(decode(keys.profileKey(state, { profile: "Gaming" })), /aktiv/);
  assert.match(decode(keys.profileKey(state, { profile: "Weg" })), /Weg\?/);
  assert.match(decode(keys.profileKey({ ...state, profile: null }, { profile: "" })), /aktiv/); // "Alle Paddocks"
});

test("value keys show level colour and progress", () => {
  const cpu = decode(keys.valueKey(state, { value: "w1/$.data.cpu" }));
  assert.match(cpu, /93 %/);
  assert.match(cpu, new RegExp(keys.COLORS.critical.replace(/[()]/g, "\\$&")));
  const print = decode(keys.valueKey(state, { value: "w2/progress" }));
  assert.match(print, /width="72"/); // 0.64 × 112
  assert.match(decode(keys.valueKey(state, { value: "gone", valueLabel: "RAM" })), /RAM/);
});

test("text from Paddock is escaped", () => {
  const evil = { ...state, paddocks: [{ id: "x", title: `</text><script>alert(1)</script>&"'`, kind: "Items", collapsed: false, visible: true }] };
  const svg = decode(keys.paddockKey(evil, { paddock: "x" }));
  assert.doesNotMatch(svg, /<script/);
  assert.match(svg, /&lt;\/text&gt;/);
});

test("long texts shrink, then get an ellipsis", () => {
  assert.equal(keys.fit("Hi", 40).size, 40);
  const long = keys.fit("Ein sehr langer Paddock-Titel, der nie passt", 24, 16);
  assert.equal(long.size, 16);
  assert.ok(long.text.endsWith("…"));
});

test("pipe name matches Paddock's rule", () => {
  delete process.env.PADDOCK_CONTROL_PIPE;
  assert.equal(pipeName("max.muster\\.."), "Paddock-maxmuster");
  assert.equal(pipeName("Jörg"), "Paddock-Jörg");
});
