# Working on this together

## First-time setup

1. Install Git, Git LFS and Unity **2022.3.62f3** (exact version).
2. Accept the GitHub invite, then:

       git lfs install
       git clone https://github.com/fannsonetti/oldgame.git
       cd oldgame
       powershell -ExecutionPolicy Bypass -File Tools/setup-git.ps1

3. Open the folder in Unity Hub. The first import takes a long time.

AI tools that drive Unity use the shared `.mcp.json`. Once, install uv and download the server it pins
(the config runs offline, so this has to happen first):

    winget install astral-sh.uv
    uvx --from mcpforunityserver==10.3.0 mcp-for-unity --help

Then restart your AI tool, with Unity open.
Project rules for agents are in `AGENTS.md` and `.claude/rules/`.

## Making a change

1. `git switch main`, then `git pull`
2. `git switch -c yourname/what-it-is`
3. Make **one** change, then commit it.
4. `git push -u origin HEAD`, then `gh pr create` (or use the button on GitHub).

Keep pull requests small. Two unrelated things are two pull requests, never one big one.
The description **always says what changed**, as a short list. A title alone is not enough.

## Merging rules

1. **Never commit straight to `main`.** Work on a short branch (`yourname/what-it-is`), open a pull request, and the other person looks at it before it is merged. Keep branches to a day or two.
2. **Update before you start and before you merge:** `git pull origin main` into your branch. Open Unity, check the Console is clean and press Play once, then merge.
3. **Lock anything that cannot be merged, before editing it.** This covers `Game.unity`, the world data, `.blend` and `.fbx` files.

       git lfs lock Assets/Scenes/Game.unity     # take it
       git lfs locks                             # see who has what
       git lfs unlock Assets/Scenes/Game.unity   # after your change is merged into main

   Tell each other too. If two people edit a locked-type file anyway, one person's work is thrown away.
4. **Stay out of `Game.unity` when you can.** Build things as prefabs, scripts or separate scenes. Only save the scene if you meant to change it (check `git status`; discard with `git restore Assets/Scenes/Game.unity`).
5. **One owner per prefab or ScriptableObject at a time.** Say what you are working on.
6. **Always commit `.meta` files with their asset**, including when moving or deleting. Move and rename inside Unity, not in Explorer.
7. **Do not re-run world generators or bulk editor menus** (terrain, scatter, scene rebuilds) without agreeing first. They rewrite huge files and can undo hand edits.
8. **Never force-push `main`.**

## Resolving a conflict

- Scripts and docs: resolve in your editor as usual.
- Prefabs, small scenes, `.asset`: `git merge` runs Unity SmartMerge automatically. If it still conflicts, keep one side and redo the other change in Unity. Do not hand-edit the YAML.
- Locked-type files: pick a side.

       git checkout --theirs -- path/to/file   # or --ours
       git add path/to/file

## Storage budget

LFS keeps a **full copy** of every version of a file. `Game.unity` is about 480 MB, and GitHub's free
allowance is about 10 GB of storage and 10 GB of downloads a month. So commit the scene only when it
really changed, and once per finished piece of work, not after every save.

## Models

`Modeling/` and `ArtSource/` are not in git. The owner does the modelling and commits the exported files under
`Assets/`. Ask for model changes instead of editing exported `.fbx` files. Editor menus that read from
`Modeling/` (for example the environment model builder) only work on the owner's machine.
