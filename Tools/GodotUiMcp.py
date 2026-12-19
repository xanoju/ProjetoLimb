"""Local, evidence-preserving UI audit helpers using the existing Godot MCP.

No simulator or game rules: all interactions go to real runtime nodes/input.
Use from repository root; instantiate Mcp with a NEW evidence directory.
"""
from __future__ import annotations
import json
from pathlib import Path
import shutil
import subprocess
import sys
import time
import urllib.request

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parent.parent


def walk(node):
    yield node
    for child in node.get("children", []):
        yield from walk(child)


class Mcp:
    def __init__(self, directory, session_id=None):
        self.directory = Path(directory).resolve()
        self.directory.mkdir(parents=True, exist_ok=False)
        self.index = 0
        self.commands = []
        self.session_id = session_id
        self.image_folder = "user://mcp_diagnostics/" + self.directory.parent.name + "/" + self.directory.name + "/"
        self.headers = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream"}
        self.sequence = 0
        self.last_request = 0.0
        self.initialized = self.rpc("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
            "clientInfo": {"name": "threadbound-ui-audit", "version": "1.0"}})
        self.headers["MCP-Protocol-Version"] = self.initialized["result"]["protocolVersion"]
        self.rpc("notifications/initialized", {}, notification=True)

    def rpc(self, method, params, notification=False):
        # The existing server enforces 100 RPC requests/minute. Reuse initialization
        # and pace requests to respect that actual server quota, without changing it.
        time.sleep(max(0, .75 - (time.monotonic() - self.last_request)))
        self.last_request = time.monotonic()
        self.sequence += 1
        request = {"jsonrpc": "2.0", "method": method, "params": params}
        if not notification:
            request["id"] = self.sequence
        with urllib.request.urlopen(urllib.request.Request("http://localhost:9080/mcp",
            data=json.dumps(request).encode("utf-8"), headers=self.headers, method="POST"), timeout=60) as response:
            if response.headers.get("Mcp-Session-Id"):
                self.headers["Mcp-Session-Id"] = response.headers["Mcp-Session-Id"]
            raw = response.read().decode("utf-8")
            result = json.loads(raw) if raw.strip() else {"http_status": response.status}
        if "Rate limit exceeded" in result.get("error", {}).get("message", ""):
            with (self.directory / f"rate-limit-{self.sequence}.json").open("x", encoding="utf-8") as evidence:
                json.dump(result, evidence, indent=2)
            print("MCP server quota reached; waiting for its request window.", flush=True)
            time.sleep(5)
            return self.rpc(method, params, notification)
        return result

    def call(self, tool, args=None, tag=None):
        args = dict(args or {})
        if self.session_id is not None and tool in {"get_runtime_scene_tree", "inspect_runtime_node",
            "get_runtime_info", "get_runtime_screenshot", "evaluate_runtime_expression",
            "call_runtime_node_method", "update_runtime_node_property", "simulate_runtime_input_event"}:
            args["session_id"] = self.session_id
        self.index += 1
        stem = f"{self.index:04d}-" + (tag or tool)
        af, rf = self.directory / (stem + "-args.json"), self.directory / (stem + ".json")
        af.write_text(json.dumps(args or {}, ensure_ascii=False), encoding="utf-8")
        reply = self.rpc("tools/call", {"name": tool, "arguments": args or {}})
        result = reply.get("result", {})
        data = result.get("structuredContent")
        if data is None and result.get("content"):
            try: data = json.loads(result["content"][0]["text"])
            except ValueError: data = {}
        data = data or {}
        failed = bool(reply.get("error") or result.get("isError") or data.get("error") or data.get("success") is False
            or data.get("stale") is True
            or data.get("status") in {"error", "timeout", "pending", "stale", "no_active_sessions"})
        with rf.open("x", encoding="utf-8") as evidence:
            json.dump({"endpoint": "http://localhost:9080/mcp", "initialize": self.initialized,
                "operation": "call", "tool": tool, "response": reply}, evidence, indent=2, ensure_ascii=False)
        self.commands.append({"method": "tools/call", "tool": tool, "arguments_file": str(af),
            "result_file": str(rf), "ok": not failed})
        (self.directory / "commands.json").write_text(json.dumps(self.commands, indent=2), encoding="utf-8")
        if failed:
            raise RuntimeError(f"{tool}: {reply.get('error') or data}; evidence: {rf}")
        return data

    def tree(self, depth=25):
        return self.call("get_runtime_scene_tree", {"max_depth": depth, "timeout_ms": 10000})

    def find(self, name, tree=None):
        matches = [node for node in walk(tree or self.tree()) if node["name"] == name]
        if len(matches) != 1:
            raise ValueError(f"Expected one node named {name}, found {len(matches)}")
        return matches[0]["path"]

    def inspect(self, path):
        return self.call("inspect_runtime_node", {"node_path": path, "timeout_ms": 10000})

    def properties(self, path):
        # The addon may return a cached inspect response while requesting refresh.
        # Read the interactive fields through a uniquely correlated expression.
        keys=["size","global_position","position","custom_minimum_size","visible","disabled",
            "text","value","selected","current_tab","scroll_vertical","scroll_horizontal",
            "mode","title","min_size","content_scale_mode","content_scale_size","editable"]
        expression="{"+",".join(json.dumps(key)+":get("+json.dumps(key)+")" for key in keys)+"}"
        return self.expression(expression,path)["value"]

    def expression(self, expression, path="/root"):
        return self.call("evaluate_runtime_expression", {"node_path": path,
            "expression": "["+expression+", "+str(time.time_ns())+"][0]", "timeout_ms": 10000})

    def input(self, event):
        return self.call("simulate_runtime_input_event", {"event": event, "timeout_ms": 10000})

    def click_at(self, x, y):
        self.input({"type": "mouse_motion", "position": {"x": x, "y": y}})
        for pressed in (True, False):
            self.input({"type": "mouse_button", "button_index": 1, "pressed": pressed,
                "position": {"x": x, "y": y}})

    def click(self, name=None, path=None):
        props = self.properties(path or self.find(name))
        root = self.properties("/root/Threadbound")
        window = self.properties("/root")
        x = props["global_position"]["x"] + props["size"]["x"] / 2
        y = props["global_position"]["y"] + props["size"]["y"] / 2
        self.click_at(x * window["size"]["x"] / root["size"]["x"],
            y * window["size"]["y"] / root["size"]["y"])

    def emit(self, name, signal, *args, path=None):
        target=path or self.find(name)
        values=", ".join(json.dumps(value,ensure_ascii=False) for value in args)
        self.expression("get_node("+json.dumps(target)+").emit_signal("+json.dumps(signal)+
            (", "+values if values else "")+")")

    def press(self, name):
        self.emit(name, "pressed")

    def option(self, name, index):
        target=self.find(name)
        self.expression("select("+str(int(index))+")",target)
        self.emit(name,"item_selected",int(index),path=target)

    def key(self, code, *, unicode=0, ctrl=False, shift=False):
        for pressed in (True, False):
            self.input({"type": "key", "keycode": code, "unicode": unicode,
                "pressed": pressed, "ctrl_pressed": ctrl, "shift_pressed": shift})

    def text(self, value):
        self.key(65, ctrl=True)
        for char in str(value):
            self.key(ord(char.upper()), unicode=ord(char))
        self.key(4194309)  # Enter / text_submitted

    def resize(self, width, height):
        self.expression(f"set_size(Vector2i({int(width)}, {int(height)}))")
        deadline = time.monotonic() + 8
        while True:
            actual = self.properties("/root")["size"]
            if actual == {"x": width, "y": height}:
                return
            if time.monotonic() >= deadline:
                raise AssertionError(f"Resize requested {width}x{height}, got {actual}")
            time.sleep(.1)

    def shot(self, name, viewport_path=None):
        args = {"format": "png", "save_path": self.image_folder + name + ".png", "timeout_ms": 10000}
        if viewport_path:
            args["viewport_path"] = viewport_path
        result = self.call("get_runtime_screenshot", args, "shot-" + name)
        source = ROOT / ".tools/appdata/Godot/app_userdata/Threadbound - Expedition Zero" / result["save_path"][7:]
        dest = self.directory / (name + ".png")
        if dest.exists():
            raise FileExistsError(dest)
        shutil.copy2(source, dest)
        return dest, result
