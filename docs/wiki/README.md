# Primal Wiki

Open `index.html` in a browser. The wiki works locally without a server or dependencies. The recipe catalog is a snapshot of `Assets/Primal/Resources/Crafting/AgeI.json`; to refresh it after game data changes, run from the project root in PowerShell:

```powershell
$data = Get-Content Assets\Primal\Resources\Crafting\AgeI.json -Raw
Set-Content docs\wiki\recipes.js -Value ('window.RECIPES = ' + $data + ';') -Encoding utf8
```

Guides reflect the project source and `docs/audit/REPORT.md` at the time of writing. Review them when gameplay changes.
