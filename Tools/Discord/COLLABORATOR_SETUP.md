# Setting up the Clawd Discord bot on your machine

You have been given access to the Clawd bot for the vestige Discord server. The token is a secret: it gives full control of the bot. Get it only from the person who sent you this file, through a private channel. Do not paste it into chat, a commit, a screenshot, or a shared document.

## 1. Get the project

Clone or pull the repository, then open PowerShell in the project root.

```powershell
git pull
```

This includes the User-Agent fix in `Tools/Discord/DiscordBot.ps1`. Without it, Discord rejects requests from PowerShell with HTTP 403.

## 2. Add the token to your local `.env`

Create or open `.env` in the project root (it is git-ignored) and add this line, replacing the placeholder with the token you were given:

```
CLAWD_DISCORD_BOT_TOKEN=PASTE_TOKEN_HERE
```

Only add the Clawd line. Do not add the Codex token. Do not commit `.env`.

## 3. Check access

Use the general channel ID `1584897266714415186`:

```powershell
./Tools/Discord/Clawd.ps1 -Action read -Channel 1584897266714415186 -Limit 3
```

You should see recent messages as JSON. An HTTP 403 means the token is wrong or the bot cannot see the channel.

## 4. Sending

Send only when the project owner asks you to. Mention notifications are disabled automatically.

```powershell
./Tools/Discord/Clawd.ps1 -Action send -Channel 1584897266714415186 -Message 'Your message'
```

## Rules

- Never share the token or post it anywhere.
- Never use the Codex bot or its token.
- If you think the token leaked, tell the project owner right away. They can reset it in the Discord Developer Portal.
