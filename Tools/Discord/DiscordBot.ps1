param(
    [Parameter(Mandatory)][ValidateSet('CODEX','CLAWD')][string]$Identity,
    [Parameter(Mandatory)][ValidateSet('read','send')][string]$Action,
    [Parameter(Mandatory)][ValidatePattern('^\d{1,22}$')][string]$Channel,
    [ValidateRange(1,20)][int]$Limit = 5,
    [ValidatePattern('^$|^\d{1,22}$')][string]$After = '',
    [ValidateRange(1,2000)][int]$MaxChars = 500,
    [string]$Message = ''
)

$ErrorActionPreference = 'Stop'
$envFile = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) '.env'
$keys = @("${Identity}_BOT_TOKEN", "${Identity}_DISCORD_BOT_TOKEN")
$token = $null
foreach ($key in $keys) {
    $token = [Environment]::GetEnvironmentVariable($key)
    if (-not $token -and (Test-Path -LiteralPath $envFile)) {
        foreach ($line in [IO.File]::ReadLines($envFile)) {
            if ($line -match ('^\s*' + [regex]::Escape($key) + '\s*=\s*(.*?)\s*$')) {
                $token = $Matches[1].Trim('"').Trim("'")
                break
            }
        }
    }
    if ($token) { break }
}
if (-not $token) { throw "Set $($keys[0]) in the project .env file or the process environment." }
$headers = @{ Authorization = "Bot $token"; 'User-Agent' = 'DiscordBot (project-tools, 1.0)' }
$url = "https://discord.com/api/v10/channels/$Channel/messages"
try {
    if ($Action -eq 'read') {
        $url += "?limit=$Limit"
        if ($After) { $url += "&after=$After" }
        $messages = @(Invoke-RestMethod -Method Get -Uri $url -Headers $headers -TimeoutSec 20)
        $result = @($messages | Sort-Object { [decimal]$_.id } | ForEach-Object {
            $content = [string]$_.content
            $truncated = $content.Length -gt $MaxChars
            if ($truncated) { $content = $content.Substring(0, $MaxChars) }
            [pscustomobject]@{ id = $_.id; time = $_.timestamp; author = $_.author.username; content = $content; truncated = $truncated; attachments = @($_.attachments).Count }
        })
        ConvertTo-Json -InputObject $result -Depth 4 -Compress
    } else {
        if ([string]::IsNullOrWhiteSpace($Message) -or $Message.Length -gt 2000) { throw 'Message must contain 1 to 2000 characters.' }
        $body = @{ content = $Message; allowed_mentions = @{ parse = @() } } | ConvertTo-Json -Depth 4 -Compress
        $sent = Invoke-RestMethod -Method Post -Uri $url -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 20
        [pscustomobject]@{ id = $sent.id; channel = $sent.channel_id } | ConvertTo-Json -Compress
    }
} catch {
    if ($_.Exception.Response) { throw "Discord request failed (HTTP $([int]$_.Exception.Response.StatusCode)). Check the channel ID, bot permissions, and token." }
    throw
}
