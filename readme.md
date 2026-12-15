# Udon Admin System

A rank-based moderation and staff toolkit for **VRChat worlds**, built with UdonSharp. It gives your world an in-world admin panel (and an optional handheld-menu copy of it) with teleports, freeze / mute / jail, timed punishments, temporary promotions, per-player speed / size / jump / gravity, noclip, camera spectating, announcements, private messages and an action log, all gated by four configurable ranks.

> Everything is driven by VRChat display names, so it works without any external service. An optional ranks file (baked into the world or hosted online) lets you manage names without re-uploading.

---

## Features

**Ranks**
- Four ranks above "no rank": **VIP (1)**, **Mod (2)**, **Admin (3)**, **Owner (4)**.
- Names can be hardcoded in the inspector, read from a ranks file (baked in or downloaded), or both.
- Every action has its own minimum rank, configurable per action.
- Temporary promotions and demotions (optionally timed) without editing any list.

**Moderation**
- Freeze, mute and jail, each optionally **timed** (type minutes in the timeout box).
- Jail sends the player a notice with **your reason** and the duration.
- **Auto-jail list**: named players are jailed whenever they are in the instance.
- Restrictions are stored **by display name**, so rejoining doesn't clear them.
- Mute silences a player for everyone using the script.
- Bring a player to you, send a player to spawn, go to a player.

**Player effects**
- Per-player **speed**, **avatar size**, **jump** and **gravity** sliders.
- Lower ranks (VIP by default) can change their *own* effects.

**Staff tools**
- **Noclip** (switches off the colliders of the world geometry you list, for the player using it only).
- **Spectate**: watch any player's view on the panel through a camera without moving, or teleport-and-follow.
- **Admin room**, **VIP room** and **staff spawn point** teleports.
- **Reset all pickups** and **Clear all**, both behind a confirm step.
- **World announcements** and **private messages** shown as a banner in front of the player.
- Scrolling **action log** (last 60 entries) with timestamps.

**Panel**
- Three-column world-space UI: player list + actions, effects + announcements, camera view + log.
- Scrollable player dropdown (up to 40 players) with names **coloured by rank**.
- Buttons are hidden automatically for ranks that can't use them.
- Register extra copies of the panel (for example a handheld menu) that stay in sync.
- Show or hide **your own objects** by rank with no wiring.

**Security**
- Every client re-checks synced changes against its own copy of the rank lists and reverts anything the sender wasn't allowed to do. See [Security model](#security-model).

---

## Requirements

- VRChat Worlds SDK 3.x with **UdonSharp** (installed through the VRChat Creator Companion).
- Unity version required by your SDK (2022.3 for current SDKs).
- A reasonably recent SDK: the script uses `OnPlayerRespawn`, the avatar eye-height API, `GetTrackingData`, `VRCObjectSync` and string loading.

## Files

| File | Where it goes | Purpose |
|---|---|---|
| `UdonAdminSystem.cs` | anywhere in `Assets/` | The admin logic (an UdonSharp behaviour) |
| `UdonAdminTeleporter.cs` | anywhere in `Assets/` | Optional rank-gated door / portal / button teleporter |
| `UdonAdminUIBuilder.cs` | `Assets/Editor/` | Editor tool that builds the panel prefab |
| `ranks.txt` | anywhere in `Assets/` | Sample ranks file |

---

## Installation

1. Create or open a VRChat world project with UdonSharp.
2. Copy the files above into your project (the builder **must** be in an `Editor` folder).
3. Create a **program asset** for each UdonSharp script: in the Project window use **Create → VRChat → Udon → Udon C# Program Asset**, name it after the script, and drag the script into its *Source Csharp Script* field. Do this for `UdonAdminSystem` (and `UdonAdminTeleporter` if you use it). Wait for the Console to finish compiling.
4. Run **Tools → Udon Admin System → Create UI Prefab**. The prefab is saved to `Assets/UdonAdminSystem/UdonAdminSystem.prefab` (a small render texture for the spectate camera is saved next to it).
5. Drag the prefab into your scene and position the panel.
6. Select the root object and fill in the names (see [Ranks](#ranks)).
7. Create empty GameObjects for the points you want and assign them (see [Scene setup](#scene-setup)).
8. Build & Test with **two or more clients** (see [Testing](#testing)).

### Scene setup

Assign these on the `UdonAdminSystem` object. Anything you leave empty simply disables that feature.

| Field | What it's for |
|---|---|
| Jail Point / Jail Radius | Where jailed players are held; they're sent back if they leave the radius |
| Admin Room Point | Target of the **Admin Room** button |
| VIP Room Point | Target of the **VIP Room** button and of VIP doors |
| Staff Spawn Point | Where players at **Tier Staff Spawn** or above (Admin by default) spawn and respawn |
| Noclip Roots | World-geometry objects whose solid colliders noclip switches off |
| Object Syncs | Pickups to reset (see below) |

Helpful menus under **Tools → Udon Admin System**:

- **Assign Scene Pickups**: fills *Object Syncs* with every object that has both a `VRCPickup` and a `VRCObjectSync`.
- **Set Noclip Roots From Selection**: select your floors / walls / props in the Hierarchy, then run it.
- **Register Selected Panel Copy**: see [Multiple panels](#multiple-panels-handheld-menu).

---

## Ranks

| Rank | Number | Notes |
|---|---|---|
| None | 0 | No panel |
| VIP | 1 | Sees the panel; limited actions |
| Mod | 2 | Core moderation |
| Admin | 3 | Everything except owner-only protections |
| Owner | 4 | Above everyone. Can't be promoted into, demoted or restricted by anyone |

Name matching is **case-insensitive** and uses the VRChat **display name**.

### Hardcoded names (recommended for Owner and Admin)

Fill **Owner Names**, **Admin Names**, **Mod Names**, **Vip Names** and **Auto Jail Names** on the script. These are baked into the world, so another player can't change them.

Two optional shortcuts also grant Admin: **Instance Owner Is Admin** (on by default) and **Master Is Admin** (off by default).

### Ranks file (optional)

The same lists can come from a text file, merged with the hardcoded names. Use either or both:

- **Ranks File**: a text asset baked into the world at upload.
- **Ranks Url**: a `VRCUrl` to a file hosted online, so you can edit ranks **without re-uploading**. It downloads when someone joins; **Reload Minutes** re-downloads on a timer (minimum 0.5, 0 = once).

Format, one entry per line (`#` or `//` starts a comment):

```text
# rank: VRChat display name
owner: ExampleOwner
admin: ExampleAdmin
mod: ExampleMod
vip: ExampleVip
jail: ExampleTroublemaker
```

Notes:
- Anyone with a rank is **never auto-jailed**; remove a person from their rank first.
- VRChat only loads strings from trusted hosts unless a player enables *Allow Untrusted URLs*. At the time of writing the trusted list includes `pastebin.com` (use the `/raw/` link), `gist.githubusercontent.com`, `*.github.io` and `*.vrcdn.cloud`. Check VRChat's current documentation.
- A player running a modification that blocks string downloads won't receive the online file. Keep people you can't afford to miss in the hardcoded lists.
- Make an online file unlisted, and make sure only you can edit it.

---

## The panel

| Area | Contents |
|---|---|
| Left | Player dropdown (coloured by rank), status line, Admin Room / VIP Room, Go To / Bring / To Spawn, Freeze / Mute / Jail, Promote / Demote / Spectate, Noclip, timeout box, Reset Pickups / Clear All, confirm bar |
| Middle | Speed, Size, Jump and Gravity sliders (each with Apply / Reset), announce / message / jail-reason text box |
| Right | Spectate camera view and the scrolling action log |

Notes on use:
- **Timeout box**: minutes for the *next* Freeze, Mute, Jail or Promote/Demote. Empty or 0 means until cleared. Maximum is one week.
- **Text box**: used for announcements, private messages and as the **jail reason**.
- **Sliders**: move the slider, then press **Apply**. **Reset** removes the effect.
- **Clear All** removes every freeze, mute, jail and effect. Temporary rank changes are *not* removed.
- Status text next to the selected player shows `FROZEN 4m`, `MUTED`, `JAILED`, `AUTO-JAIL`, `RANK=MOD 30m`, `SPD x1.5` and so on.

---

## Default permissions

Every minimum rank is configurable on the script (**1 = VIP, 2 = Mod, 3 = Admin, 4 = Owner**; the VIP room can also be set to 0 = everyone).

| Action | Default minimum rank |
|---|---|
| Go To a player | VIP |
| Change **your own** speed / size / jump / gravity | VIP |
| VIP Room | VIP |
| Bring, Send to spawn | Mod |
| Freeze, Mute, Jail | Mod |
| Speed / Size / Jump / Gravity on others | Mod |
| Announce, Private message | Mod |
| Admin Room, Spectate | Mod |
| View action log | Mod |
| Staff spawn point | Admin |
| Reset Pickups, Clear All | Admin |
| Noclip | Admin |
| Promote / Demote | Admin |

Setting an action to **4** makes it Owner-only.

### Rank rules

- You can only act on players of a **lower rank** than yours, never on yourself, and never on an Owner.
- You can **never change your own rank**.
- Promote / Demote moves someone **one step**, and you can only grant a rank **one below your own**. Admins can raise people to Mod; only an Owner can create Admins. Owner is only ever granted through the name lists.
- Returning someone to their normal rank simply removes the override.

---

## Teleporter doors

`UdonAdminTeleporter` turns any object with a collider into a rank-gated teleporter. Each one has its own settings:

- **System**: the scene's admin object.
- **Min Tier**: 0 = everyone, 1 VIP, 2 Mod, 3 Admin, 4 Owner.
- **Destination**: where it sends players.
- **Rank Destinations** (optional): a different destination per rank (index 0 none, 1 VIP, 2 Mod, 3 Admin, 4 Owner).
- **Teleport On Trigger Enter**: walk-through portal instead of click-to-use.
- **Denied Message**: shown to players without the rank.

Frozen or jailed players can't use teleporters.

---

## Multiple panels (handheld menu)

One admin object can drive several copies of the panel, all showing and controlling the same state.

1. Place the prefab in the world. **Keep the admin object itself active for every player.** It is the script that receives commands, so it must not live inside a menu that gets switched off.
2. In the scene, duplicate the placed prefab's `AdminCanvas` (Ctrl+D) and move the copy onto your menu. Duplicate the **scene instance**, not the prefab asset.
3. Select the copy and run **Tools → Udon Admin System → Register Selected Panel Copy**.

Sliders, the text box and the timeout box stay in step across panels. If you rebuild the prefab, delete old copies and make new ones.

### Your own objects by rank

On the script, drag objects into **Visible To Vip / Mod / Admin / Owner**. They are hidden from anyone below that rank (re-applied on every refresh) and shown again when a player gains the rank. Your own menu logic is otherwise left alone.

(The older `Gate Objects` / `Gate Perms` pair is used internally by the builder. Entries without a matching permission are treated as "any ranked player".)

---

## Security model

Udon runs on every player's own machine, so a modified client can write any synced value or claim any rank. The script therefore never trusts incoming changes:

- Receivers check, using **their own** rank lists, that whoever changed the synced state (VRChat reports the object's owner) had the rank for that specific change, including the target-rank and one-rank-below rules, and revert anything that fails. Rejected changes show as *Blocked unauthorised …* on the panel and are written to the VRChat output log.
- **Verify Senders** (on by default) controls this.
- **Strict Initial Sync** (off by default): when on, a late joiner only accepts the instance's existing state from an owner who has a rank. When off, existing freezes / mutes / jails survive even if all staff have left.

What this **cannot** prevent: a modified client can still ignore restrictions on its *own* machine (movement, jail position, speed, size). Use VRChat's own moderation (kick, ban, group tools) for that. Mute still works because each listener applies it locally. The action log is cosmetic and can be forged. Hardcode your Owner and Admin names: they are part of the world itself, so another player can't change them.

---

## Other settings

| Setting | Default | Meaning |
|---|---|---|
| Confirm Destructive | on | Confirm step before Clear All / Reset Pickups |
| Release To Spawn | on | Jailed players respawn at spawn when released |
| Staff Spawn Window | 20 s | How long after joining a late-loading rank can still send you to the staff spawn |
| Noclip Vertical Speed | 4 | Up / down speed. E or Space up, Q or Ctrl down, right thumbstick in VR |
| Noclip Return On Exit | on | Return to where you started when noclip ends |
| Spectate With Camera | on | Show the view on the panel; off = teleport and follow (double-tap jump to exit) |
| Spectate Distance / Match Facing | 1.5 / off | Follow-mode behaviour |
| Banner Distance / Height / Scale | 1 / 0.2 / 0.0012 | How the announcement banner is placed in front of the player |
| Role colours | | Owner purple, Admin red, Mod blue, VIP gold |

### Debug options

Leave these **off** in a published world.

- **Debug Allow Self Target**: lets you freeze / mute / jail yourself for testing.
- **Debug Ignore Tier Rule**: lets you target players of equal or higher rank, handy with two clients on one account.
- **Debug Log**: writes sync and announcement activity to the log.

---

## Testing

Networked behaviour (Bring, Freeze, Mute, Jail, announcements, rank changes) **cannot be tested in ClientSim**, which doesn't simulate other players' clients. Use **VRChat SDK → Build & Test** with *Number of Clients* of 2 or more and *Force Non-VR*.

Two local clients share your account name, so they share a rank. To test targeting, tick **Debug Ignore Tier Rule** (and **Debug Allow Self Target** for self-effects), or set **Master Is Admin** on and remove your name from the lists so only the first client is staff.

---

## Troubleshooting

| Problem | Likely cause |
|---|---|
| "program source reference is not valid" | No program asset for the script: create one and link the source script |
| Panel is hidden | Your name isn't in a list, or the rank file hasn't loaded (check spelling) |
| Commands do nothing on other players | The admin object is inactive on their client, or you're testing in ClientSim |
| Your menu items don't hide | Put them in **Visible To …** (not `Gate Objects`) |
| Banner invisible | Raise **Banner Scale** (it's reset on start; resizing the object won't stick) |
| Spectate camera black | Rebuild the prefab so the camera and its render texture are created |
| Mute doesn't silence | It sets voice range to 0 m; other scripts that set voice values can fight it |
| Everything on a copied panel is dead | Duplicate the *scene instance*, then run **Register Selected Panel Copy** |

## Limitations

- Ranks are matched by **display name**, which players can change.
- State lives only while the instance exists; it isn't saved between instances.
- Up to 40 players in the dropdown and 60 log lines.
- The panel is built by an editor tool; large layout changes mean rebuilding the prefab and re-registering copies.

---

## License

MIT License

Copyright (c) 2026 kershvrc

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.