"use strict";
// Property inspector for all Paddock actions. The plugin sends the current profiles, paddocks and values;
// the chosen entry is stored in the action's settings.

let socket, uuid, action, settings = {};

const kind = () => action.slice("io.github.smaxxup.paddock.".length);

function send(event, payload) {
  socket.send(JSON.stringify({ event, context: uuid, action, payload }));
}

function fill(select, entries, current, placeholder) {
  select.replaceChildren();
  if (placeholder) select.append(new Option(placeholder, ""));
  for (const { value, label } of entries) select.append(new Option(label, value));
  // Keep a saved choice visible even if Paddock doesn't know it (not running, renamed).
  if (current && !entries.some((e) => e.value === current)) select.append(new Option(`${current} (nicht gefunden)`, current));
  select.value = current ?? "";
}

function show(options) {
  document.getElementById("offline").hidden = options.connected;
  const k = kind();
  for (const el of document.querySelectorAll("[data-for]")) el.hidden = el.dataset.for !== k;

  fill(document.getElementById("profile"), options.profiles.map((p) => ({ value: p, label: p })), settings.profile ?? "", "Alle Paddocks");
  fill(document.getElementById("paddock"), options.paddocks.map((f) => ({ value: f.id, label: f.title })), settings.paddock, "– wählen –");
  fill(document.getElementById("value"),
    options.values.map((v) => ({ value: v.id, label: `${v.paddock} · ${v.label} (${v.text})` })), settings.value, "– wählen –");
}

function save(field, select, labelField, labelOf) {
  select.addEventListener("change", () => {
    settings[field] = select.value;
    if (labelField) settings[labelField] = labelOf(select); // shown on the key while Paddock is not running
    send("setSettings", settings);
  });
}

save("profile", document.getElementById("profile"));
save("paddock", document.getElementById("paddock"), "paddockTitle", (s) => s.selectedOptions[0]?.text ?? "");
save("value", document.getElementById("value"), "valueLabel", (s) => (s.selectedOptions[0]?.text ?? "").split(" · ").pop().replace(/ \(.*\)$/, ""));

// Called by the Stream Deck app.
// eslint-disable-next-line no-unused-vars
function connectElgatoStreamDeckSocket(port, propertyInspectorUuid, registerEvent, info, actionInfo) {
  uuid = propertyInspectorUuid;
  const parsed = JSON.parse(actionInfo);
  action = parsed.action;
  settings = parsed.payload?.settings ?? {};
  show({ connected: true, profiles: [], paddocks: [], values: [] });

  socket = new WebSocket(`ws://127.0.0.1:${port}`);
  socket.onopen = () => {
    socket.send(JSON.stringify({ event: registerEvent, uuid }));
    send("sendToPlugin", { request: "options" });
  };
  socket.onmessage = (e) => {
    const message = JSON.parse(e.data);
    if (message.event === "sendToPropertyInspector" && message.payload?.options) show(message.payload.options);
    if (message.event === "didReceiveSettings") settings = message.payload?.settings ?? settings;
  };
}
window.connectElgatoStreamDeckSocket = connectElgatoStreamDeckSocket;
