# Run once per clone, from anywhere inside the repo.
$merge = "C:/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Data/Tools/UnityYAMLMerge.exe"
if (-not (Test-Path $merge)) { throw "Install Unity 2022.3.62f3 in Unity Hub first (or edit the path in this script)." }

git lfs install --local
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver "'$merge' merge -p %O %B %A %A"
git config merge.unityyamlmerge.recursive binary
git config lfs.locksverify true          # refuse to push files someone else has locked
git config lfs.setlockablereadonly false # keep files writable so Unity and editor scripts can save
git config pull.rebase false
Write-Host "Git is set up."
