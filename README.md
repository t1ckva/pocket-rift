# Pocket Rift

Mixed Reality tower defense for Meta Quest, in a low-poly Clash Royale-like style.
The board is placed on a real table or floor with the controller, enemies walk the path, the player builds towers.

**Engine:** Unity 6000.4.0f1, URP, Meta XR Core SDK 207, MR Utility Kit 207, OpenXR (Android / Quest).

## Structure

| Folder | What |
|---|---|
| `Assets/PocketRift/Models` | FBX: map, Mage / Frost / Cannon towers, Gold Well (3 levels each) |
| `Assets/PocketRift/Prefabs` | `PocketRift_Map`, `MageTower`, `FrostTower`, `CannonTower`, `GoldWell` |
| `Assets/PocketRift/Scripts` | board placement (MR), path, towers, gold economy, desktop test mode |
| `Assets/PocketRift/Editor` | menu **Pocket Rift**: project setup, MR setup, Quest APK build |
| `Assets/Scenes/PocketRift_MR.unity` | main MR scene |
| `Art/` | Blender generators (`*_generator.py`), `.blend` files, renders, greybox screenshots |
| `Docs/` | screenshots for the project report |

## Run

- **Without a headset:** open `PocketRift_MR`, press Play. Desktop test mode: RMB + mouse look, WASD move, LMB place the board / collect gold, R re-place.
- **Windows player without a headset:** run `PocketRift.exe -desktop` to open the test room. Press Esc to cancel moving a board that was already placed.
- **Quest Link:** Meta Horizon Link app, then Play.
- **APK:** menu **Pocket Rift > Build Quest APK** → `Builds/PocketRift.apk`.

## Regenerating models

```
blender -b --factory-startup -P Art/mage_tower/mage_tower_generator.py -- --mode final --out Art/mage_tower/final
```
Then copy the FBX into `Assets/PocketRift/Models/...` and run **Pocket Rift > Update Towers (no scene changes)**.

Units: 1 Unity unit = 1 map tile; the board is scaled as a whole for table / floor in MR.
