"use strict";
// End-to-end check without a Stream Deck: plays the Stream Deck app (WebSocket server), starts the real plugin,
// places one key per action and presses some of them. Needs a running Paddock – for an isolated one start it with
//   set PADDOCK_CONTROL_PIPE=Paddock-e2e  and  Paddock.exe --config <dir> --render-test <dir> --render-delay 60
// and run this script with the same PADDOCK_CONTROL_PIPE.

const { spawn } = require("child_process");
const path = require("path");
const fs = require("fs");
const { WebSocketServer } = require("ws");

const PREFIX = "io.github.smaxxup.paddock.";
const out = process.argv[2]; // optional folder for the key images
const images = {};
const events = [];

const server = new WebSocketServer({ port: 0, host: "127.0.0.1" });
server.on("listening", () => {
  const port = server.address().port;
  const plugin = spawn(process.execPath, [path.join(__dirname, "..", "io.github.smaxxup.paddock.sdPlugin", "bin", "plugin.js"),
    "-port", String(port), "-pluginUUID", "TESTUUID", "-registerEvent", "registerPlugin", "-info", "{}"], { stdio: "inherit" });
  setTimeout(() => { console.log("timeout"); plugin.kill(); process.exit(1); }, 20000);

  server.on("connection", (ws) => {
    const sendTo = (event, action, context, payload) => ws.send(JSON.stringify({ event, action: PREFIX + action, context, payload }));
    ws.on("message", async (data) => {
      const msg = JSON.parse(data);
      events.push(msg.event);
      if (msg.event === "registerPlugin") {
        // Wait for the plugin's pipe connection, then put keys on the "device".
        await new Promise((r) => setTimeout(r, 1500));
        sendTo("willAppear", "toggle", "k-toggle", { settings: {} });
        sendTo("willAppear", "search", "k-search", { settings: {} });
        sendTo("willAppear", "profile", "k-profile", { settings: { profile: "" } });
        sendTo("willAppear", "collapse", "k-collapse", { settings: { paddock: process.env.E2E_PADDOCK || "" } });
        sendTo("willAppear", "value", "k-value", { settings: { value: process.env.E2E_VALUE || "" } });
        sendTo("propertyInspectorDidAppear", "value", "k-value", {});
        await new Promise((r) => setTimeout(r, 800));
        const before = images["k-toggle"];
        sendTo("keyDown", "toggle", "k-toggle", { settings: {} });
        await new Promise((r) => setTimeout(r, 1500));
        const hiddenShown = images["k-toggle"] !== before && /Ausgeblendet/.test(decodeURIComponent(images["k-toggle"]));
        sendTo("keyDown", "toggle", "k-toggle", { settings: {} }); // back to visible
        await new Promise((r) => setTimeout(r, 1500));
        console.log("toggle key changed to 'Ausgeblendet':", hiddenShown);
        console.log("toggle key back to 'Sichtbar':", /Sichtbar/.test(images["k-toggle"]));
        console.log("value key:", images["k-value"]?.match(/<text[^>]*>([^<]*)<\/text>/g)?.map((t) => t.replace(/<[^>]+>/g, "")).join(" | "));
        if (out) {
          fs.mkdirSync(out, { recursive: true });
          for (const [ctx, img] of Object.entries(images)) fs.writeFileSync(path.join(out, ctx + ".svg"), img.slice(img.indexOf(",") + 1));
        }
        plugin.kill();
        process.exit(hiddenShown ? 0 : 1);
      }
      if (msg.event === "setImage") images[msg.context] = msg.payload.image;
      if (msg.event === "sendToPropertyInspector") console.log("inspector options:", JSON.stringify(msg.payload.options).slice(0, 400));
      if (msg.event === "showAlert") console.log("alert on", msg.context);
    });
  });
});
