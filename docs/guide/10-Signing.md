# Signed mods (ModSignatureHelper)

The repositories of the mods are public: anyone can build a copy of a mod, change it (or hide malware in it) and
upload it again to the Steam Workshop under the same name. Signing lets ModLib **tell the player** whether the mod
they run has the files its author signed, whose keys the author publishes, and who published the Workshop item it
comes from. It does not block anything (see [Limits](#limits)): it warns.

ModLib holds **no key and no address**: each mod declares where its public keys are, ModLib only checks.

## What the player sees

- **On the title screen**: the version button of each mod (`TitleScreenKit`) shows the **verdict** of its checks as an
  icon left of its name: green check mark **Confirmed** (every check the mod declares passed), amber `!` **Not verified**
  (no problem found, but not every check could tell: a check not ended, offline, no key published yet, not signed, no
  check declared), red cross **Danger** (a check found a problem, or another mod patched the checks). A click opens a menu at the mouse (`UIPopupMenu`):
  **Check genuine mod** (with the icon and the name of the verdict) and **Open save data folder** (the cache folder of the
  mod).
- **The check window** (`ModSignatureHelper.OpenCheckWindow(modId, title)`): a banner with the verdict (its icon, its
  name, what it means), then a card per check **the mod declares** (a check it does not declare is not shown: not
  signed, no key source, not a Workshop item, code not checked): its icon, its name, what it checks, a chip (`CheckRow.State`) **Passed**
  (green), **Not verified** (amber: the check could not tell, e.g. offline or no key published yet: not a sign of a fake
  copy), **Problem** (red: a sign of a fake or changed copy) or **Checking** (grey), and why it did not pass; for **Peers**, a card per mod that declared it trusts this mod: **Cross-check by &lt;that mod&gt;**.
  A check is green only when nothing patched the checks: when another mod patched the checks of ModLib
  (`CorePatchedBy`) or the code of the mod (`Patched`), every card is a problem and the window says why. At the bottom: the
  legend and, for a mod that did not pass, the warning of malware.
- **On the screen, during the whole game** (title screen and in the game, top-left corner, above every window, does not
  take clicks), two separate groups: the mods with a **problem** in red, each with the checks that found it, e.g.
  `Taoist  Steam: SomeoneElse !  Cross-check by Dao of Creation !`, then a warning that a fake mod may carry malware or a
  virus (check the mods, reinstall them from the pages of their authors); the mods **not verified** in amber, each with
  the checks that could not tell, e.g. `Dao of Creation  fpage.site ?  Steam ?`, then a note that it is not a sign of a
  fake copy (checked again at the next start). Nothing is shown when every mod passed. Hidden in the promo runs of the autotest (`AutoTestRunner.IsPromoRun`) and with
  `ModSignatureHelper.OverlayOff`.
- **At the start of the game** (from the title screen, when the checks ended or after `WARN_WAIT_MS` = 20 s): a window
  with the problems of every mod (texts `libtxt999990129`-`146`); **later in the game**, a new problem (a patch found by
  the Code check) opens it again, each problem once. A change of the key source domain or of the Workshop publisher gets
  the button **Trust the change** (`AcceptChanges`: pinned again, checked again). If another mod patched the checks of
  ModLib, a red line `ModLib Code ! <who>` comes first on the screen and in the window.

A mod that is not signed, declares no key source, trusts no mod and was never signed is not shown and not checked.

## The five checks

Each runs at every start, in the background, **independently** (one failing or offline does not stop the others), with
the data of the former starts (`signature.pin.json` in the global cache folder of the mod: `mod/<id>/globals/`,
outside the Workshop folder, so a copy of the mod cannot change it).

| Check | Network | What it checks | Results |
|---|---|---|---|
| **Files** | no | SHA-256 of the files of the mod folder against `ModSignature.json` (each listed file present and equal, no unlisted DLL / file of `ModCode/`), then `ModSignature.sig` against the keys **kept from the last key source** | `Valid`, `NoKey` (first start: no key kept yet), `Tampered`, `BadSignature`, `KeyRevoked`, `VersionRevoked`, `SignatureRemoved` (signed in a former start, not now), `Unsigned` |
| **Source** | HTTPS, fetched again at **every** start | the key source at `SIGNATURE_KEY_URL`: https only, no redirect, at most 256 KB, `modId` of the mod; the signature of the manifest with the key `keyId`, not revoked, the version not revoked. Its **domain is pinned** the first time; the keys of that domain are kept for the Files check | `Verified`, `Unreachable` (offline: the Files check still works), `DomainChanged`, `UnknownKey`, `BadSignature`, `KeyRevoked`, `VersionRevoked`, `BadSource`, `NotHttps`, `Unsigned` (a key source but no signature), `NoKeys` (a key source without keys yet: not a problem, its `workshopIds` count) |
| **Steam** | HTTPS, fetched again at every start | the Workshop item the mod is loaded from (its folder `steamapps/workshop/content/1468810/<item>`), its publisher asked to **Steam** (`ISteamRemoteStorage/GetPublishedFileDetails`, name from the public profile): Steam answers it, not the mod. With the `workshopIds` of the kept key source: the item must be one of them; without them, the publisher is pinned the first time | `Listed`, `Published` (publisher shown, no list yet), `NotListed` (a re-upload), `PublisherChanged`, `Unreachable`, `NotWorkshop` (a local mod) |
| **Code** | no | the code **running**: the DLL the assembly of the entry class was loaded from (ModLib may run a copy of it from its own folder; for the Workshop item of ModLib, `ModLib.dll` too) has the SHA-256 the manifest lists for it; and, **every `PATCH_SCAN_MS` = 10 s during the whole game**, the Harmony patches: a method of the mod patched by another assembly (not ModLib, not a mod it trusts), or a check of ModLib (`ModSignatureHelper`, `LicenseHelper`, and the `System.Security.Cryptography`, `System.IO`, `System.Net`, `System.Numerics`, `Newtonsoft.Json` they run on) patched by any other assembly (`CorePatchedBy`) | `Intact`, `AssemblyChanged`, `Patched` (with the Harmony id and assembly of the patch; it stays until the game ends), `NotChecked` (no manifest, or a DLL loaded from memory: the patches are still scanned) |
| **Peers** | no / Steam | each mod the mod **trusts** (`SIGNATURE_TRUSTS`, below), checked against the anchors **the trusting mod wrote in its own code**, not against what the peer declares: signed by one of the keys (manifest signature and every file), else its Workshop item published by one of the Steam publishers. A copy of the peer cannot change those anchors: they are in the (signed) code of the other mod | `Genuine`, `Fake` (another author, a changed file, not signed while a key was expected), `Missing` (not loaded: not shown), `Unknown` (a local unsigned mod with only a publisher anchor), `Unreachable` |

## For the author of a mod

### 1. A key pair (once)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/new-signing-key.ps1 -KeyId 2026-12 -ModId <mod id> -WorkshopIds <Workshop item id>
```

It writes the private key to `%USERPROFILE%\.modsign\<KeyId>.xml` (refused inside a git repository; readable by the
current Windows user only) and prints the public key and a key source. **Never commit the private key**; keep a backup
(a lost key is replaced by a new id, never recovered). For a CI: secret `MOD_SIGNING_KEY` (the XML or its base64) and
`MOD_SIGNING_KEY_ID`.

### 2. The key source (HTTPS, on a site of the author)

```json
{
  "modId": "<mod id>",
  "workshopIds": ["<Workshop item id>"],
  "keys": [ { "id": "2026-12", "publicKey": "<base64url RSA-2048 modulus>", "revoked": false } ],
  "revokedVersions": []
}
```

- `keys`: every key that signed a release still in use. A new key is **added** (the old releases stay valid); a leaked
  key gets `"revoked": true` (its releases are warned).
- `revokedVersions`: versions withdrawn (a serious bug, a release signed by a leaked key): warned even offline (the
  Files check uses the kept key source).
- `workshopIds`: the Workshop items of the mod; any other item that loads this mod id is warned as a re-upload.
- Served over https from a domain the author keeps (the domain is pinned by every player: changing it later warns
  every player once). GitHub Pages, the author's website...: any static file works. The answer is not followed on a
  redirect.

### 3. The mod declares it (entry class)

```csharp
public const string SIGNATURE_KEY_URL = "https://<author domain>/keys/<mod id>.json";
public const string SIGNATURE_NAME = "My Mod";   // optional: the name on the screen (else LICENSE_NAME, SUPPORT_NAME, the mod id)
```

ModLib reads the constants as metadata (`CacheHelper` → `ModSignatureHelper.Register`, as `LICENSE_*`): an older ModLib
ignores them.

Optional, the mods this mod trusts (an addon and its base mod, two mods that call each other):

```csharp
public const string SIGNATURE_TRUSTS =
    "<other mod id>=key:<base64url public key of its author>,steam:<SteamID64 of its publisher>;" +
    "<another mod id>=steam:<SteamID64>";
```

`;` or new lines between the mods, `,` between the anchors of a mod; one anchor is enough, a key is the stronger one
(`new-signing-key.ps1` prints the `<mod id>=key:...` anchor of a new key). A key of the other author added later is
written here too (the anchors are not taken from its key source). The mod asks the result of the mods it declared only:

```csharp
switch (ModSignatureHelper.Verify("<other mod id>"))   // the calling assembly is the asking mod
{
    case ModSignatureHelper.PeerStatus.Genuine: /* call it */ break;
    case ModSignatureHelper.PeerStatus.Pending: /* not checked yet: ask again later (OnChecked) */ break;
    case ModSignatureHelper.PeerStatus.Fake: /* do not call it; the player was warned */ break;
}
```

The patches of the methods of a mod made by a mod it trusts are not warned (an addon may patch its base mod). The
checks of ModLib (`IsProtectedCheck`) are watched whatever the trusts: a patch of them by any mod is `CorePatchedBy`.

**The trusts of ModLib** (2.4.11): ModLib is always loaded, so it cross-checks the mods of its author (`SIGNATURE_TRUSTS`
of `3385996759/.../ModMain.cs`): Taoist `nE7UL2`, Dao of Creation `rLvJjS`, Myriad Races `tzPClH`, each by its public
key and, while not every Workshop item of them is signed, the Steam publisher of ModLib. A copy of one of them that
removed its own signature and `SIGNATURE_KEY_URL` is still shown: **Cross-check by ModLib: Fake**. A mod of another
modder is not in that list: it declares its own `SIGNATURE_TRUSTS` (ModLib, its base mod...); a key of another author
is never added to ModLib. The publisher anchor is temporary: an unsigned Workshop copy changed on the machine of the
player passes through it, and it is removed once every one of these mods is signed on the Workshop (then an unsigned
copy is `Fake`).

### 4. Sign each release

**Steam Workshop: automatic.** Give the project its key id, `"signingKeyId": "2026-12"` in
`<ProjectId>/scripts/settings.json`: `copy-to-steam.ps1` (and `copy-both-to-steam.ps1`, `rebuild-and-deploy`, the
VS Code tasks that copy to Steam) signs the Workshop folder `<workshop>/<project id>` right after the copy, with
`%USERPROFILE%\.modsign\<signingKeyId>.xml`; the folder uploaded is then the folder signed. A machine without that key
file copies the mod unsigned, with a warning; a failed signature stops `copy-to-steam` (exit 1). A dependency copied by
`copy-both-to-steam` (the ModLib submodule) is signed by its own `signingKeyId` when its key is on the machine. Do not
change a file of the Workshop folder between the copy and the upload (the game's mod editor writes only into
`debug/Mod_<id>` there: no file of code, not checked).

**By hand** (another folder, a build released without `copy-to-steam`): after the last build, **before** the upload
and the zip:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/sign-mod.ps1 -KeyFile $env:USERPROFILE\.modsign\2026-12.xml -KeyId 2026-12
```

It writes `ModSignature.json` (mod id, version, key id, SHA-256 of every file of `debug/Mod_<id>` except
`ModProject/`) and `ModSignature.sig` (RSASSA-PKCS1-v1_5 SHA-256, base64url) at the root of `debug/Mod_<id>`, then
checks the signature. `-ModFolder` signs another folder (a `debug-ml-<version>` build: each folder released is signed).
`-PublicKey` refuses a private key that is not the published one. `-ModId` signs a folder not named `Mod_<id>` (the
Workshop folder `<project id>`: `copy-to-steam` passes it).

`build-project.ps1` removes the signature of the former build (it no longer matches): sign again after the last
build. Check the result as the game does, also on the Workshop folder after an upload:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/verify-mod.ps1 -ModFolder <folder> -KeySource https://<author domain>/keys/<mod id>.json
```

To let a website show the signed files of each release (FPage reads them), attach **one** file to the GitHub release,
`ModSignatures.json`, made after every released folder was signed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/bundle-signatures.ps1 -Out <release folder>/ModSignatures.json
```

It holds every signed build of the project (`debug/Mod_<id>`: variant `null`; `debug-ml-<ver>/Mod_<id>`: variant
`debug-ml-<ver>`; or `-Folders "<variant>=<path>"`): `{"v":1,"builds":[{"variant","manifest":"<base64 of the exact bytes
of ModSignature.json>","sig":"<ModSignature.sig>"}]}`, 8 builds and 2 MB at most. The file is not signed itself: the
website checks each manifest with the keys of the key source, never with keys of the release.

**Release made by a CI** (GitHub Actions, as ModLib's `release.yml`): `package-release.ps1 -Sign` signs each zipped
folder as it is zipped (the main build and each `-ml-<version>` folder, whose resources are copied by the CI) and writes
`dist/ModSignatures.json`; the workflow attaches it to the release. The private key comes from the repository secrets
(Settings > Secrets and variables > Actions, or `gh secret set`), never from a file of the repository:

```powershell
# gh auth login once; the repository: the GitHub remote origin of the current folder (or -Repo <owner>/<name>)
powershell -NoProfile -ExecutionPolicy Bypass -File GuiGuBaHuang-ModLib/scripts/release/set-signing-secrets.ps1 -KeyId 2026-12 -ModId <mod id>
```

`set-signing-secrets.ps1` checks the key (private, RSA-2048+, exponent 65537), sends it as base64 through the standard
input of `gh secret set` (never on a command line or in a file) with its id, and prints the public key and the
`SIGNATURE_TRUSTS` anchor; `-WhatIf` checks only, `-PerMod` names the secrets `..._<mod id>`. VS Code (ModLib): tasks
"Release: New Signing Key" and "Release: Set Signing Secrets".

A repository releasing several mods with different keys: `MOD_SIGNING_KEY_<mod id>` / `MOD_SIGNING_KEY_ID_<mod id>`.
Without a key the release is made unsigned (a warning). The Steam Workshop upload is not made by the CI: the folder
uploaded is signed on the machine of the author by `copy-to-steam` (`signingKeyId`, above) with the same key.

On the machine of the author, `MODLIB_SIGNATURE_DEV=1` (environment variable) stops the warning "signed before, not
signed now" while unsigned builds are tested; it changes nothing for the players.

## Formats

- `ModSignature.json`: `{"v": 1, "modId", "version", "keyId", "issued" (unix s), "files": {"<path with />": "<sha256 hex>"}}`.
  The signature covers its exact bytes (no canonical form: the file is not rewritten).
- `ModSignature.sig`: base64url of the RSASSA-PKCS1-v1_5 SHA-256 signature of those bytes, RSA-2048+, exponent 65537
  (as `LICENSE_PUBLIC_KEY`: `LicenseHelper.VerifyRsaSha256`, BigInteger only, works on every MelonLoader).
- `signature.pin.json` (game data): `Domain`, `Source` (the last key source of that domain), `PublisherId`,
  `PublisherName`, `Signed`.

## API

`ModSignatureHelper` (ModLib 2.4.8+): `Register(modId, entryType)`, `Mods`, `Get(modId)` (an `Info`: `Files`, `Source`,
`Steam`, `Runtime`, `RuntimeDetail`, `Peers`, `Domain`, `PublisherName`, `WorkshopId`, `Manifest`, `Pin`), `OnChecked`
(worker thread), `Verify(peerModId)`, `CorePatchedBy`, `ScanPatches(force)`, `AcceptChanges`, `OverlayOff`,
2.4.9: `CheckRows(modId)` / `VerdictOf(modId)` (the checks of a mod as the player sees them, `Confirmed` / `Warning` / `Danger`),
`OpenCheckWindow(modId, title)`, `VerdictIcon(verdict)`; pure: `Evaluate(modId, info, mods, corePatchedBy)`, `VerdictOf(rows)`,
`CheckFiles`, `CheckWithSource`, `VerifySignature`, `ParseManifest`, `ParseKeySource`, `ParseKeyUrl`,
`WorkshopIdOfPath`, `EvaluateSteam`, `ParseTrusts`, `CheckPeerFiles`, `IsProtectedCheck`.

## Limits

Everything in the folder of a mod can be changed by whoever makes a copy: its code, `SIGNATURE_KEY_URL`, the manifest.
So:

- **A copy that changed every check can look valid**: its own key, its own key source on its own domain. What it
  cannot change: the **domain shown** (not the author's), the **Steam publisher** (asked to Steam), and on a machine that
  ran the original before, the **pinned** domain / publisher / "was signed" (warned).
- A player who installs such a copy **first** pins it. The protection then is what the screen shows (domain, Steam
  publisher), the official pages of the author, and the report / takedown of the re-upload on the Steam Workshop.
- A copy without any signature and key source is not checked at all on a machine that never ran the original.
- The Code check sees the **Harmony** patches (the way mods change code). A mod that changes the results another way
  (reflection on the fields of `ModSignatureHelper`, a native hook, a patched `0Harmony`) is not seen: a check inside
  the game cannot be safe from code running in the same game. Such code is what the security scan of the repositories
  and the review of a Workshop item look for.
- The Peers check is as strong as the trusting mod: a copy of both mods can change both. It protects a genuine mod
  against a fake **other** mod it works with.
- The license of the repository decides what others may do with the code (redistribution, Workshop uploads): signing
  only shows which copy is the author's.
