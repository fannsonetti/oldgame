param([string]$Command = 'ping', [string]$Parameters = '{}')
$ErrorActionPreference = 'Stop'
$client = [Net.Sockets.TcpClient]::new()
try {
    $client.Connect('127.0.0.1', 6400)
    $stream = $client.GetStream(); $stream.ReadTimeout = 45000; $stream.WriteTimeout = 45000
    $welcome = ''
    while (($byte = $stream.ReadByte()) -ne 10) { if ($byte -lt 0) { throw 'Bridge closed before handshake' }; $welcome += [char]$byte }
    if ($welcome -notlike 'WELCOME UNITY-MCP*') { throw "Unexpected bridge handshake: $welcome" }
    $payload = [Text.Encoding]::UTF8.GetBytes((@{type=$Command;params=($Parameters | ConvertFrom-Json)} | ConvertTo-Json -Depth 30 -Compress))
    $header = [BitConverter]::GetBytes([uint64]$payload.Length); [Array]::Reverse($header)
    $stream.Write($header,0,8); $stream.Write($payload,0,$payload.Length)
    function Read-Exact([int]$count) { $buffer = [byte[]]::new($count); $offset=0; while($offset -lt $count) { $n=$stream.Read($buffer,$offset,$count-$offset); if($n -le 0) { throw 'Bridge closed during response' }; $offset+=$n }; return ,$buffer }
    $responseHeader=Read-Exact 8; [Array]::Reverse($responseHeader); $length=[BitConverter]::ToUInt64($responseHeader,0)
    if ($length -gt 67108864) { throw 'Bridge response exceeds 64 MiB' }
    [Text.Encoding]::UTF8.GetString((Read-Exact ([int]$length)))
} finally { $client.Dispose() }
