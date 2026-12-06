"""Exercise the installed stdio launcher as the unprivileged client of a synthetic test budget."""
import json
import os
from pathlib import Path
import pwd
import signal
import socket
import subprocess
import tempfile


def check_isolation():
    service = pwd.getpwnam("lunchmoney-mcp")
    launcher = Path("/usr/local/libexec/lunchmoney-mcp-launch")
    executable = Path("/opt/lunchmoney-mcp/LunchMoney.Mcp")
    profile = executable.with_name("profile.json")
    for path in (launcher, executable, profile):
        for component in (path, *path.parents):
            assert not os.access(component, os.W_OK), f"Writable installation path: {component}"

    prefix = ["sudo", "-n", "-u", service.pw_name, "--"]
    for command in ([str(launcher), "unexpected"], ["/usr/bin/true"]):
        assert subprocess.run(prefix + command, capture_output=True, timeout=5).returncode != 0

    with socket.socket(socket.AF_UNIX) as bus:
        try:
            bus.connect(f"/run/user/{service.pw_uid}/bus")
        except PermissionError:
            pass
        else:
            raise AssertionError("The client can connect to the service bus")

    # Run in a disposable guest with this Codex connection as the only active MCP session.
    pid = int(subprocess.check_output(["pgrep", "-x", "-u", str(service.pw_uid), executable.name]))
    for path in (profile, Path(service.pw_dir) / ".local/share/keyrings/login.keyring",
                 Path(f"/proc/{pid}/mem")):
        try:
            with path.open("rb"):
                pass
        except PermissionError:
            continue
        raise AssertionError(f"The client can read {path}")


def verify(workdir):
    env = {"HOME": os.environ["HOME"], "PATH": os.environ["PATH"], "CODEX_HOME": workdir}
    # Use a fresh registration. Never load the operator's Codex sessions or credentials.
    subprocess.run([
        "codex", "mcp", "add", "lunchmoney", "--", "/usr/bin/sudo", "-n",
        "-u", "lunchmoney-mcp", "--", "/usr/local/libexec/lunchmoney-mcp-launch",
    ], cwd=workdir, env=env, check=True)
    proc = subprocess.Popen(
        ["codex", "app-server", "--listen", "stdio://"], cwd=workdir, env=env,
        stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True,
    )
    sequence = 0

    def send(message):
        proc.stdin.write(json.dumps(message) + "\n")
        proc.stdin.flush()

    def call(method, params):
        nonlocal sequence
        sequence += 1
        send({"id": sequence, "method": method, "params": params})
        for line in proc.stdout:
            response = json.loads(line)
            if response.get("id") == sequence:
                if "error" in response:
                    raise RuntimeError(f"Codex rejected {method}")
                return response["result"]
        raise RuntimeError("Codex exited before replying")

    try:
        call("initialize", {"clientInfo": {"name": "launcher-test", "version": "1"},
                            "capabilities": {"experimentalApi": True}})
        send({"method": "initialized", "params": {}})
        thread = call("thread/start", {"cwd": workdir, "ephemeral": True})["thread"]["id"]
        status = call("mcpServerStatus/list", {"threadId": thread, "serverName": "lunchmoney"})
        tools = status["data"][0]["tools"]
        assert set(tools) == {"list_accounts", "list_transactions"}

        def tool(name, args):
            reply = call("mcpServer/tool/call", {"threadId": thread, "server": "lunchmoney",
                                                  "tool": name, "arguments": args})
            if reply.get("isError"):
                raise RuntimeError(f"Tool failed: {name}")
            return reply["structuredContent"]

        expected = {"accounts": [{"alias": "phase3-fixture", "fields": ["date", "amount", "currency"]}]}
        if tool("list_accounts", {}) != expected:
            raise RuntimeError("The installed profile must be the synthetic deployment fixture.")
        check_isolation()
        args = {"account": "phase3-fixture", "start_date": "2026-01-01", "end_date": "2026-01-31", "limit": 1}
        first = tool("list_transactions", args)
        assert first == {"transactions": [{"date": "2026-01-03", "amount": "12.5000", "currency": "eur"}],
                         "next_offset": 1}
        second = tool("list_transactions", dict(args, offset=first["next_offset"]))
        assert second == {"transactions": [{"date": "2026-01-04", "amount": "7.2500", "currency": "eur"}],
                          "next_offset": None}
    finally:
        proc.stdin.close()
        proc.terminate()
        try:
            proc.wait(timeout=5)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()


def timeout(signum, frame):
    raise TimeoutError("Codex smoke test timed out")


if __name__ == "__main__":
    signal.signal(signal.SIGALRM, timeout)
    signal.alarm(40)
    with tempfile.TemporaryDirectory(prefix=".codex-launch-test-", dir=Path.home()) as workdir:
        verify(workdir)
    print("Codex discovery, process isolation, and both transaction pages passed.")
