# Linux configuration

The tested setup uses Ubuntu 24.04 x86-64, systemd, sudo, and GNOME Keyring. Use a separate administrator login for installation. The Unix account running Codex should have only the launcher grant described below.

## Publish and install

From an administrator-trusted checkout, use the .NET 10 SDK to publish a self-contained executable.

```sh
dotnet publish src/LunchMoney.Mcp -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -o artifacts/linux-x64
```

Copy the resulting directory to the target machine. From inside that trusted release directory, create the service identity and grant launcher access to the intended Codex login. Replace `YOUR_CODEX_LOGIN` with that login name.

```sh
sudo apt install gnome-keyring libsecret-tools dbus-user-session libglib2.0-bin
sudo groupadd --system lunchmoney-clients
sudo useradd --system --user-group --create-home --home-dir /var/lib/lunchmoney-mcp \
  --shell /usr/sbin/nologin lunchmoney-mcp
sudo chmod 0700 /var/lib/lunchmoney-mcp
sudo usermod -aG lunchmoney-clients YOUR_CODEX_LOGIN
sudo loginctl enable-linger lunchmoney-mcp
sudo systemctl start "user@$(id -u lunchmoney-mcp).service"
sudo install -d -m 0755 /opt/lunchmoney-mcp /usr/local/libexec
sudo install -m 0755 LunchMoney.Mcp /opt/lunchmoney-mcp/
sudo install -m 0755 deploy/lunchmoney-mcp-launch deploy/lunchmoney-mcp-unlock /usr/local/libexec/
sudo visudo -cf deploy/lunchmoney-mcp.sudoers && \
  sudo install -m 0440 deploy/lunchmoney-mcp.sudoers /etc/sudoers.d/lunchmoney-mcp
sudo visudo -c
```

## Get a Lunch Money API key

Lunch Money calls API keys **access tokens**. To create one:

1. Sign in to Lunch Money and select the budget account this server should read using the account switcher in the upper-right corner.
2. Open **Settings → Developers**, or go directly to the [Developers page](https://my.lunchmoney.app/developers).
3. Enter a descriptive label, such as `Lunch Money MCP`, and a reason for using the API, then request a new access token.
4. Copy the token when it appears; Lunch Money only shows it when it is created. Store it in the service keyring using the `secret-tool` prompt in the next section.

Tokens belong to the selected budget account. Use that same budget for the profile's `budget_id`. Keep the token out of `profile.json`, command arguments, and source control. You can revoke it on the Developers page. See Lunch Money's [official access token guide](https://developers.lunchmoney.app/getting-started#getting-an-access-token).

## Profile and credential

Create `profile.json` with the expected budget's `/me.account_id` and the financial accounts Codex may see. Use `manual` or `plaid`. Dates are always visible. Optional fields are `amount` (includes currency), `payee`, and `category_id`.

```json
{
  "name": "household",
  "budget_id": 123,
  "accounts": [
    { "alias": "groceries", "type": "manual", "id": 42, "fields": ["amount", "category_id"] }
  ]
}
```

Install the profile, unlock the service keyring, and enter the Lunch Money token at the `secret-tool` prompt. Use the profile's name as the final argument.

```sh
sudo install -o root -g lunchmoney-mcp -m 0640 profile.json /opt/lunchmoney-mcp/profile.json
sudo -H -u lunchmoney-mcp /usr/local/libexec/lunchmoney-mcp-unlock
sudo -H -u lunchmoney-mcp env DBUS_SESSION_BUS_ADDRESS="unix:path=/run/user/$(id -u lunchmoney-mcp)/bus" \
  secret-tool store --label='Lunch Money' application lunchmoney-mcp profile household
```

The unlock helper starts a headless keyring in the service user's systemd session and masks that user's desktop keyring units. Run it again after reboot or locking. Rotation takes effect on the next query. Profile changes take effect when the MCP process restarts.

## Connect Codex

Start a fresh login for the group membership to take effect. As the Codex user, register the fixed stdio command.

```sh
codex mcp add lunchmoney -- /usr/bin/sudo -n -u lunchmoney-mcp -- /usr/local/libexec/lunchmoney-mcp-launch
```

Start a new Codex session and call `list_accounts` to verify the configured aliases and field grants. [Usage](USAGE.md)

## Verification

Run the automated suite with `dotnet test -c Release`. Deployment was tested in a disposable Ubuntu 24.04.5 guest with Codex CLI 0.174.0-alpha.17. The [Codex deployment test](tests/deployment/codex-smoke.py) called both tools against a synthetic HTTPS API through the installed production binary and read two pages. Cancelling an in-flight MCP call closed the upstream request within four seconds, and the same session accepted another call.

The client's only sudo grant was the argument-free launcher. Checks confirmed that the service used the expected UID, executable, working directory, and clean environment. The client could neither modify the install paths nor access the profile, keyring, service bus, or server memory. The guest used synthetic credentials throughout.
