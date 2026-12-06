using System.Collections.Concurrent;
using System.Diagnostics;
using LunchMoney.TestHost;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class PrivateKeyringTests
{
    [Fact]
    public async Task Private_GNOME_keyring_handles_missing_rotation_duplicates_lock_and_cancellation()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        var home = Directory.CreateTempSubdirectory("lm-keyring-");
        try
        {
            var control = Directory.CreateDirectory(Path.Combine(home.FullName, "control")).FullName;
            var env = new Dictionary<string, string?>
            {
                ["HOME"] = home.FullName, ["XDG_RUNTIME_DIR"] = home.FullName,
                ["XDG_DATA_HOME"] = Path.Combine(home.FullName, "data"),
                ["XDG_CONFIG_HOME"] = Path.Combine(home.FullName, "config"),
                ["GNOME_KEYRING_CONTROL"] = control, ["PATH"] = "/usr/bin:/bin",
                ["DBUS_SESSION_BUS_ADDRESS"] = $"unix:path={home.FullName}/bus"
            };
            using var bus = Start(env, "dbus-daemon", "--session", "--nofork", "--nopidfile",
                "--print-address=1", $"--address={env["DBUS_SESSION_BUS_ADDRESS"]}");
            try
            {
                (await bus.StandardOutput.ReadLineAsync(ct)).ShouldStartWith("unix:path=");
                using var daemon = Start(env, "gnome-keyring-daemon", "--foreground", "--unlock",
                    "--components=secrets", $"--control-directory={control}");
                try
                {
                    await daemon.StandardInput.WriteAsync("disposable-keyring-password");
                    daemon.StandardInput.Close();
                    await Run(env, ct, null, "gdbus", "wait", "--session", "--timeout", "5", "org.freedesktop.secrets");
                    var stderr = new ConcurrentQueue<string>();
                    var dll = typeof(FixtureHost).Assembly.Location;
                    await using var client = await McpClient.CreateAsync(new StdioClientTransport(new()
                    {
                        Command = "dotnet", Arguments = [dll, "keyring"], EnvironmentVariables = env,
                        StandardErrorLines = stderr.Enqueue
                    }), cancellationToken: ct);
                    var args = new Dictionary<string, object?>
                    {
                        ["account"] = "groceries", ["start_date"] = "2026-01-01", ["end_date"] = "2026-01-31"
                    };
                    Task<CallToolResult> Query() => client.CallToolAsync("list_transactions", args, cancellationToken: ct).AsTask();
                    Task Store(string token, string slot) => Run(env, ct, token, "secret-tool", "store",
                        "--label=disposable", "application", "lunchmoney-mcp", "profile", "test", "slot", slot);

                    static void Error(CallToolResult result, string message)
                    {
                        result.IsError.ShouldBe(true);
                        result.StructuredContent.ShouldBeNull();
                        result.Content.OfType<TextContentBlock>().Single().Text.ShouldBe($"An error occurred invoking 'list_transactions': {message}");
                    }

                    (await client.ListToolsAsync(cancellationToken: ct)).Count.ShouldBe(2);
                    Error(await Query(), "Credential unavailable.");
                    await Store("synthetic-demo-token", "one");
                    (await Query()).IsError.ShouldNotBe(true);
                    await Store("invalid token with spaces", "one");
                    Error(await Query(), "Credential unavailable.");
                    await Store("rejected-rotated-token", "one");
                    Error(await Query(), "Upstream request failed.");
                    await Store("synthetic-demo-token", "one");
                    (await Query()).IsError.ShouldNotBe(true);
                    await Store("another-synthetic-token", "two");
                    Error(await Query(), "Credential unavailable.");
                    await Run(env, ct, null, "secret-tool", "clear", "application", "lunchmoney-mcp",
                        "profile", "test", "slot", "two");
                    (await Query()).IsError.ShouldNotBe(true);
                    await Run(env, ct, null, "secret-tool", "lock", "--collection=login");
                    Error(await Query(), "Credential unavailable.");
                    (await client.CallToolAsync("list_accounts", cancellationToken: ct)).IsError.ShouldNotBe(true);

                    // Suspend only this fixture's daemon. Lookup must cancel while the service is unresponsive.
                    await Run(env, ct, null, "kill", "-STOP", daemon.Id.ToString());
                    await Run(env, ct, null, "dotnet", dll, "cancel-lookup");
                    string.Join('\n', stderr).ShouldBeEmpty();
                }
                finally { Stop(daemon); }
            }
            finally { Stop(bus); }
        }
        finally { home.Delete(recursive: true); }
    }

    private static Process Start(Dictionary<string, string?> env, string command, params string[] args)
    {
        var info = new ProcessStartInfo(command)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment.Clear();
        foreach (var pair in env) info.Environment[pair.Key] = pair.Value;
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    private static async Task Run(Dictionary<string, string?> env, CancellationToken ct, string? input,
        string command, params string[] args)
    {
        using var process = Start(env, command, args);
        try
        {
            if (input is not null) await process.StandardInput.WriteAsync(input);
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            process.ExitCode.ShouldBe(0, command);
        }
        finally { Stop(process); }
    }

    private static void Stop(Process process)
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        process.WaitForExit();
    }
}
