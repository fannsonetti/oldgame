# Joins pictures into one sheet: sheet.ps1 out.png columns width file1 file2 ...
param([string]$Out, [int]$Columns, [int]$Width, [Parameter(ValueFromRemainingArguments = $true)][string[]]$Files)
Add-Type -AssemblyName System.Drawing
$first = [System.Drawing.Image]::FromFile((Resolve-Path $Files[0])); $h = [int]($Width * $first.Height / $first.Width); $first.Dispose()
$rows = [math]::Ceiling($Files.Count / $Columns); $sheet = New-Object System.Drawing.Bitmap ($Columns * $Width), ($rows * $h); $g = [System.Drawing.Graphics]::FromImage($sheet); $font = New-Object System.Drawing.Font 'Arial', 12
for ($k = 0; $k -lt $Files.Count; $k++) {
    $p = [System.Drawing.Image]::FromFile((Resolve-Path $Files[$k])); $x = ($k % $Columns) * $Width; $y = [math]::Floor($k / $Columns) * $h
    $g.DrawImage($p, $x, $y, $Width, $h); $g.DrawString([IO.Path]::GetFileNameWithoutExtension($Files[$k]), $font, [System.Drawing.Brushes]::Yellow, $x + 4, $y + 4); $p.Dispose()
}
$sheet.Save([IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).Path, $Out))); $g.Dispose(); $sheet.Dispose()
