"""Small, dependency-free MCP diagnostic client for the local Godot editor.

Uses the existing HTTP MCP endpoint, not the CLI REST API. Credentials are never
written to evidence. Run --help for examples and pass JSON arguments by file.
"""
from __future__ import annotations

import argparse
import json
import os
from pathlib import Path
import sys
import urllib.error
import urllib.request

URL = "http://localhost:9080/mcp"


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("operation", choices=("list", "call"))
    parser.add_argument("tool", nargs="?")
    parser.add_argument("--args-file", type=Path)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--token-env", help="Optional environment variable NAME; never a token value")
    options = parser.parse_args()
    if options.out.exists():
        parser.error("The evidence output already exists; choose a new path.")
    if options.operation == "call" and not options.tool:
        parser.error("call requires a tool name")
    try:
        arguments = json.loads(options.args_file.read_text(encoding="utf-8-sig")) if options.args_file else {}
    except (OSError, ValueError):
        parser.error("Unable to read a valid JSON arguments file.")
    if not isinstance(arguments, dict):
        parser.error("The JSON arguments must be an object.")
    headers = {"Content-Type": "application/json", "Accept": "application/json, text/event-stream"}
    if options.token_env:
        token = os.environ.get(options.token_env)
        if not token:
            parser.error("The requested token environment variable is unavailable.")
        headers["Authorization"] = "Bearer " + token
    sequence = 0

    def rpc(method: str, params: dict, *, notification: bool = False):
        nonlocal sequence
        sequence += 1
        request = {"jsonrpc": "2.0", "method": method, "params": params}
        if not notification:
            request["id"] = sequence
        with urllib.request.urlopen(urllib.request.Request(
            URL, data=json.dumps(request).encode("utf-8"), headers=headers, method="POST"
        ), timeout=60) as response:
            session = response.headers.get("Mcp-Session-Id")
            if session:
                headers["Mcp-Session-Id"] = session
            raw = response.read().decode("utf-8")
            if not raw.strip():
                return {"http_status": response.status}
            if response.headers.get("Content-Type", "").startswith("text/event-stream"):
                events = [json.loads(line[5:].strip()) for line in raw.splitlines() if line.startswith("data:")]
                return next((event for event in reversed(events) if event.get("id") == request.get("id")), {})
            return json.loads(raw)

    try:
        initialized = rpc("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
            "clientInfo": {"name": "threadbound-local-diagnostics", "version": "1.0"}})
        if "error" in initialized:
            raise RuntimeError("MCP initialization returned an error.")
        headers["MCP-Protocol-Version"] = initialized.get("result", {}).get("protocolVersion", "2024-11-05")
        rpc("notifications/initialized", {}, notification=True)
        if options.operation == "list":
            result = rpc("tools/list", {})
        else:
            result = rpc("tools/call", {"name": options.tool, "arguments": arguments})
        options.out.parent.mkdir(parents=True, exist_ok=True)
        with options.out.open("x", encoding="utf-8") as evidence:
            json.dump({"endpoint": URL, "initialize": initialized, "operation": options.operation,
                "tool": options.tool, "response": result}, evidence, ensure_ascii=False, indent=2)
            evidence.write("\n")
        tool_result = result.get("result", {})
        data = tool_result.get("structuredContent", {})
        failed = ("error" in result or tool_result.get("isError", False)
            or data.get("success") is False or bool(data.get("error")) or data.get("status") == "error")
        if options.operation == "list":
            print(json.dumps({"tools": [tool["name"] for tool in result.get("result", {}).get("tools", [])],
                "evidence": str(options.out)}, ensure_ascii=False))
        else:
            print(json.dumps({"tool": options.tool, "ok": not failed, "evidence": str(options.out)}, ensure_ascii=False))
        return 1 if failed else 0
    except (urllib.error.URLError, TimeoutError, OSError, ValueError, RuntimeError) as error:
        # Do not print HTTP headers, token values, or the user's global config.
        print(f"MCP request failed ({type(error).__name__}): {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
