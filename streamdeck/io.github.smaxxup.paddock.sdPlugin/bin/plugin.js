"use strict";
// Paddock for Stream Deck. Talks to the Stream Deck app over its plugin WebSocket (SDK version 2 protocol) and to
// Paddock over a local named pipe. No network access, no other dependencies than "ws".

const WebSocket = require("ws");
const { PaddockLink } = require("./paddock-link");
const keys = require("./keys");

const PREFIX = "io.github.smaxxup.paddock.";
const ACTIONS = {
  toggle: { render: (state) => keys.toggleKey(state), press: () => ["toggle"] },
  search: { render: (state) => keys.searchKey(state), press: () => ["search"] },
  profile: { render: keys.profileKey, press: (s) => ["profile", { name: s.profile || null }] },
  collapse: { render: keys.paddockKey, press: (s) => (s.paddock ? ["collapse", { paddock: s.paddock }] : null) },
  value: { render: keys.valueKey, press: () => null },
};

const args = {};
for (let i = 2; i < process.argv.length - 1; i += 2) args[process.argv[i].replace(/^-/, "")] = process.argv[i + 1];

const paddock = new PaddockLink();
const contexts = new Map(); // context → { kind, settings, image }
let socket;

function send(event, context, payload) {
  if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ event, context, payload }));
}

function kindOf(action) {
  return action.startsWith(PREFIX) ? action.slice(PREFIX.length) : null;
}

/** Redraws a key; skips unchanged images so a busy Paddock doesn't flood the Stream Deck. */
function render(context) {
  const entry = contexts.get(context);
  if (!entry) return;
  const image = ACTIONS[entry.kind].render(paddock.state, entry.settings);
  if (image === entry.image) return;
  entry.image = image;
  send("setImage", context, { image, target: 0 });
}

/** What the property inspector offers in its lists. */
function options() {
  const s = paddock.state;
  return {
    connected: !!s,
    profiles: s?.profiles ?? [],
    paddocks: s?.paddocks.map((f) => ({ id: f.id, title: f.title, kind: f.kind })) ?? [],
    values: s?.values.map((v) => ({ id: v.id, label: v.label, paddock: v.paddock, text: v.text })) ?? [],
  };
}

async function onKeyDown(context) {
  const entry = contexts.get(context);
  if (!entry) return;
  const command = ACTIONS[entry.kind].press(entry.settings);
  if (!command) return;
  try {
    await paddock.request(...command);
  } catch (error) {
    send("showAlert", context);
    send("logMessage", undefined, { message: `Paddock: ${error.message}` });
  }
}

function onMessage(raw) {
  let message;
  try {
    message = JSON.parse(raw);
  } catch {
    return;
  }
  const { event, action, context, payload } = message;
  const kind = action ? kindOf(action) : null;
  switch (event) {
    case "willAppear":
      if (!kind || !ACTIONS[kind]) return;
      contexts.set(context, { kind, settings: payload?.settings ?? {}, image: null });
      render(context);
      break;
    case "willDisappear":
      contexts.delete(context);
      break;
    case "didReceiveSettings": {
      const entry = contexts.get(context);
      if (entry) {
        entry.settings = payload?.settings ?? {};
        render(context);
      }
      break;
    }
    case "keyDown":
      onKeyDown(context);
      break;
    case "propertyInspectorDidAppear":
      send("sendToPropertyInspector", context, { options: options() });
      break;
    case "sendToPlugin":
      if (payload?.request === "options") send("sendToPropertyInspector", context, { options: options() });
      break;
  }
}

function connect() {
  socket = new WebSocket(`ws://127.0.0.1:${args.port}`);
  socket.on("open", () => socket.send(JSON.stringify({ event: args.registerEvent, uuid: args.pluginUUID })));
  socket.on("message", (data) => onMessage(data.toString()));
  socket.on("close", () => process.exit(0)); // the Stream Deck app restarts plugins itself
  socket.on("error", () => {});
}

paddock.on("state", () => {
  for (const context of contexts.keys()) render(context);
});

if (require.main === module) {
  connect();
  paddock.start();
}

module.exports = { ACTIONS, kindOf };
