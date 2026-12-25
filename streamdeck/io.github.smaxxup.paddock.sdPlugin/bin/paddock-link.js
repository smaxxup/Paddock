"use strict";
// Connection to the running Paddock over its local named pipe (see Paddock.Core/Control/ControlProtocol.cs).
// One JSON object per line. After "subscribe" Paddock pushes {"event":"state"} whenever something changes.
// Reconnects on its own, so Paddock can be started or restarted at any time.

const net = require("net");
const os = require("os");
const { EventEmitter } = require("events");

const RECONNECT_MS = 3000;
const REQUEST_TIMEOUT_MS = 4000;
const MAX_LINE = 1024 * 1024;

/** Same rule as ControlProtocol.PipeName: per user, letters and digits only. */
function pipeName(userName = os.userInfo().username) {
  const custom = process.env.PADDOCK_CONTROL_PIPE;
  return custom && custom.length > 0 ? custom : "Paddock-" + [...userName].filter((c) => /[\p{L}\p{N}]/u.test(c)).join("");
}

class PaddockLink extends EventEmitter {
  constructor(name = pipeName()) {
    super();
    this.path = "\\\\.\\pipe\\" + name;
    this.state = null; // last state from Paddock, null while not connected
    this.connected = false;
    this._socket = null;
    this._buffer = "";
    this._nextId = 1;
    this._pending = new Map();
    this._timer = null;
    this._stopped = false;
  }

  start() {
    this._stopped = false;
    this._connect();
  }

  stop() {
    this._stopped = true;
    clearTimeout(this._timer);
    this._socket?.destroy();
  }

  /** Sends a command ("toggle", "profile", …); resolves with Paddock's answer or rejects with a message. */
  request(cmd, fields = {}) {
    if (!this.connected) return Promise.reject(new Error("Paddock läuft nicht."));
    const id = this._nextId++;
    return new Promise((resolve, reject) => {
      const timeout = setTimeout(() => {
        this._pending.delete(id);
        reject(new Error("Paddock antwortet nicht."));
      }, REQUEST_TIMEOUT_MS);
      this._pending.set(id, { resolve, reject, timeout });
      this._socket.write(JSON.stringify({ id, cmd, ...fields }) + "\n");
    });
  }

  _connect() {
    if (this._stopped) return;
    const socket = net.connect(this.path);
    this._socket = socket;
    socket.setEncoding("utf8");
    socket.on("connect", () => {
      this.connected = true;
      this._buffer = "";
      this.request("subscribe").then((answer) => this._setState(answer.state)).catch(() => socket.destroy());
    });
    socket.on("data", (chunk) => this._onData(chunk));
    socket.on("error", () => {}); // "close" follows and handles the reconnect
    socket.on("close", () => {
      const wasConnected = this.connected;
      this.connected = false;
      for (const { reject, timeout } of this._pending.values()) {
        clearTimeout(timeout);
        reject(new Error("Verbindung zu Paddock getrennt."));
      }
      this._pending.clear();
      if (wasConnected || this.state !== null) this._setState(null);
      if (!this._stopped) this._timer = setTimeout(() => this._connect(), RECONNECT_MS);
    });
  }

  _onData(chunk) {
    this._buffer += chunk;
    if (this._buffer.length > MAX_LINE && !this._buffer.includes("\n")) {
      this._socket.destroy(); // not Paddock talking
      return;
    }
    let newline;
    while ((newline = this._buffer.indexOf("\n")) >= 0) {
      const line = this._buffer.slice(0, newline).trim();
      this._buffer = this._buffer.slice(newline + 1);
      if (line.length > 0) this._onMessage(line);
    }
  }

  _onMessage(line) {
    let message;
    try {
      message = JSON.parse(line);
    } catch {
      return;
    }
    if (message.event === "state") {
      this._setState(message.state);
      return;
    }
    const pending = this._pending.get(message.id);
    if (!pending) return;
    this._pending.delete(message.id);
    clearTimeout(pending.timeout);
    if (message.ok) {
      if (message.state) this._setState(message.state);
      pending.resolve(message);
    } else pending.reject(new Error(message.error || "Befehl abgelehnt."));
  }

  _setState(state) {
    this.state = state ?? null;
    this.emit("state", this.state);
  }
}

module.exports = { PaddockLink, pipeName };
