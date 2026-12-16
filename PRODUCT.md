# PRIMAL

## Platform
Unity 2022.3.62f3 desktop game, built-in render pipeline and uGUI.

## Product purpose
A prehistoric survival game intended for seamless solo and five-player cooperative worlds. The main menu shows only the local survivor; each world gathers its party at its own campfire lobby.

## Confirmed constraints
Reuse existing male and female FBX geometry, textures, animation clips, shaders, audio, save data and settings. The main menu has exactly Load World, Create World, Settings, Credits and Quit. Create World takes a name, seed and survival preset (Abundance, The Hunt, Long Winter); both it and Load World lead to the world lobby, where characters are chosen, friends invited and the host starts once everyone is ready. No separate solo/multiplayer save modes. No clothing or armor items exist yet.

## Brand commitments
The supplied reference governs composition: weathered stone PRIMAL lettering, red ochre mammoth-hunting pictographs, a primitive underline, the supplied warm serif navigation and right-fading amber selection; the campsite and current logo must remain. No opaque main-menu panel or fixed party-capacity badge from the reference. Barlow remains the body and HUD face. Warm firelight contrasts with a cold dusk forest. Keep interface elements crisp outside the low-resolution PS1 world rendering. No subtitle.

## Implementation evidence
Assets/Art/Characters contains the established models. Assets/Primal contains the existing menu, environment and rendering implementation. Steam SDK and multiplayer transport are not configured. A clearly identified local testing service is permitted by the brief; it must not claim to send invitations or launch networked worlds. Gameplay is being developed concurrently in another chat.
