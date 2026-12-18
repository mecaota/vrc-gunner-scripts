# Changelog

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package uses [Semantic Versioning](https://semver.org/). While the version is 0.x, minor versions may break the API.

このファイルの形式は Keep a Changelog に従います。版は Semantic Versioning です。0.x の間は、マイナー版でも API が変わることがあります。

## [Unreleased]

## [0.20.0] - 2026-12-12

### Changed / 変更

- Single shots that hit a player are now checked again on that player's own device when the shot reaches the body (`recheckOnImpact`, on by default; turn it off on a rig to keep the old behavior decided only when fired). If the body has moved away between the shot reaching that device and reaching the body, the hit is dropped on that device: receivers get neither `_OnHit` nor `_OnHitGone`, the slot is not `hitLive`, and no impact sound or impact particles play. `recheckSlack` (default 0.1 m) adds margin to the body radius so a shot that grazed an arm or leg is not dropped when the player did not move. Movement during the network delay before the shot reaches that device cannot be checked, so a player who dodged, teleported or respawned during that delay is still hit, and short-range or fast shots are rarely dropped. Other devices still show the hit; shots decided as misses when fired still never hit; streams are not rechecked.
- プレイヤーに当たった単発の弾は、ぶつかる位置まで来た瞬間に、撃たれた本人の端末でもう一度体に触れているかを確かめるようになりました(`recheckOnImpact`、既定でオン。これまでどおり撃った瞬間だけで決めるには rig でオフにしてください)。確かめられるのは、本人の端末が弾を受け取ってから、弾が体にぶつかる位置まで来るまでの間の動きだけです。その間に体が外れていれば、本人の端末では当たりになりません。受け手の `_OnHit` も `_OnHitGone` も呼ばれず、`hitLive` も偽のままで、着弾音や着弾パーティクルも出ません。`recheckSlack`(既定 0.1 m)は、確かめ直すときに体の半径に足す余裕です。動いていないのに、手足をかすめた弾が外れになるのを防ぎます。本人の端末が弾を受け取るまでの通信の遅れの間の動きは確かめられません。その間に避けた、テレポートした、リスポーンした場合は、これまでどおり当たります。近距離の弾や速い弾は、ほとんど外れになりません。ほかの端末ではこれまでどおり当たりになり、撃った瞬間に外れと決まった弾もこれまでどおり当たりません。連射は確かめ直しません。

## [0.19.1] - 2026-11-25

### Fixed / 修正

- The bundled UdonSharp program assets were stale, so the Inspector showed errors in Play mode. They are rebuilt from the current scripts.
- 同梱の UdonSharp プログラムの .asset が古く、Play 中に Inspector でエラーが出ていたのを直しました。今のスクリプトから作り直しています。

## [0.19.0] - 2026-11-25

### Breaking changes / 互換性のない変更

- Streams always keep hitting. `GunnerEmitter.streamHitMode` (Stop at first hit / Keep hitting) and `GunnerController.HitOnce` / `HitKeep` are removed. An emitter set to Stop at first hit (the old default) now records a hit every `streamHitInterval` while its particles touch something, and the first hit no longer clears its flying particles. If the Collision module of the emitter's particle system is on, the particles now stop when they hit a wall. Depending on the layers in **Collides With**, they may also stop at the shooter's body. Unity drops the old value; there is nothing to move. Scripts that use the removed constants must drop them.
- 連射は、いつも当たり続けるようにしました。`GunnerEmitter.streamHitMode`(1回で止める/当たり続ける)と、`GunnerController.HitOnce`・`HitKeep` を削除しました。「1回で止める」(以前の初期値)にしていた射出口は、粒子が何かに触れている間、「当たりの間隔」(`streamHitInterval`)ごとに当たりを記録するようになります。最初の当たりで、飛んでいる粒子が消えることもなくなります。射出口の Particle System で Collision を入れていると、粒子はその当たり判定で壁に止まるようになります。**Collides With** の層によっては、撃つ人の体でも止まります。古い値は Unity が捨てるので、移す作業はありません。削除した定数を使っているスクリプトは直してください。
- A hand controller whose **When it hits** is After release now hits every Hit interval after the trigger is released (until the Release window ends or nothing is in flight), instead of once. A hit may be recorded beyond a wall even after the visible particle has vanished at it.
- 手持ちの発射器で「当たるとき」を「離してから」にしていると、離した後に1回だけでなく、「当たりの間隔」ごとに当たるようになります(「離した後の時間」が過ぎるか、飛んでいる粒子が無くなるまで)。見た目の粒子が壁で消えても、壁の向こうで当たりが記録されることがあります。
- A stream on an emitter with `preFireClip` now waits for the clip like a single shot: the stream starts at `_AnimFire`, on this device and on others. `StopStream()` before that cancels it. Until then `_IsStreaming()` is false and `_IsPreFiring()` is true. While another pre-fire clip plays, a stream start follows the single-shot rule: it is ignored if its emitters have a pre-fire clip, and starts at once if they have none. Before, a stream ignored the pre-fire clip and started at once.
- `preFireClip` のある射出口の連射は、単発と同じく撃つ前のクリップを待つようにしました。`_AnimFire` の合図で、この端末でもほかの人の画面でも連射が始まります。合図の前に `StopStream()` を呼ぶと、連射は始まりません。合図までは `_IsStreaming()` が偽、`_IsPreFiring()` が真です。ほかの撃つ前のクリップが流れている間の連射の開始は、単発と同じく、射出口に撃つ前のクリップがあれば受け付けず、無ければすぐ始まります。以前は、連射は撃つ前のクリップを使わずにすぐ始まっていました。
- Restarting a stream does not reset the hit interval: it keeps counting, so the first hit after releasing and pressing again can come up to `streamHitInterval` later.
- 連射を始め直しても、当たりの間隔は数え直しません。間隔は数え続けるので、離して押し直した後の最初の当たりは、最大で `streamHitInterval` 遅れることがあります。
- Turning collision back on with `_SetCollision(true)` does not reset the hit interval either.
- `_SetCollision(true)` で当たり判定を入れ直しても、当たりの間隔は数え直しません。

## [0.18.1] - 2026-11-25

### Fixed / 修正

- A single shot requested while the post-fire clip was blending back to rest could miss its signal and not fire. The switch to rest is now instant, so end `postFireClip` in the rest pose. Press **Sync Animator** on the rig again.
- 撃った後のクリップから休みへ移る間に撃つと、合図を逃して撃たないことがあったのを直しました。休みへは一瞬で切り替わるので、`postFireClip` は休みの姿勢で終えてください。rig の「Animator にそろえる」を押し直してください。
- The pre-fire clip sometimes stayed on its last frame for one more clip length after shooting. It now moves on at its end without waiting for `GunnerPre<n>`; with no `_AnimFire` event it may play twice instead. Press **Sync Animator** on the rig again; the checks warn until you do.
- 撃った後も、撃つ前のクリップが最後の姿勢のままクリップ1本分止まることがあったのを直しました。`GunnerPre<n>` が下りるのを待たずに、クリップの終わりで移ります。`_AnimFire` の Event が無いクリップは、止まる代わりに2回流れることがあります。rig の「Animator にそろえる」を押し直してください。押し直すまで、点検が警告を出します。

## [0.18.0] - 2026-11-25

This version renames `GunnerRig` to `GunnerController` and merges `GunnerStream` into it, replaces the emitter's `pivot`, `linkBones` and limits with one list, and removes the `GameObject > Gunner` menus. Existing scenes need the steps below.

この版では、`GunnerRig` を `GunnerController` に改名して `GunnerStream` をそこへ統合し、射出口の `pivot`・`linkBones`・可動域を 1 つの一覧にまとめ、`GameObject > Gunner` のメニューを削除しました。既存のシーンは、下の手順が要ります。

### Breaking changes / 互換性のない変更

- `GunnerRig` is renamed `GunnerController`. Scene references are kept. Scripts that use the type, including `GunnerHitReceiver` overrides such as `_OnHit(GunnerController rig)`, must use the new name.
- `GunnerRig` を `GunnerController` に改名しました。シーンの参照は残ります。型を使っているスクリプトは、`_OnHit(GunnerController rig)` のような `GunnerHitReceiver` の override も含めて、新しい名前に直してください。
- `GunnerStream` is merged into `GunnerController`; Stream emitters work without it. Remove the Missing Script and the empty Udon Behaviour left on the GameObject that had it. `GunnerStream.HitOnce` / `HitKeep` are now `GunnerController.HitOnce` / `HitKeep`.
- `GunnerStream` を `GunnerController` に統合しました。この部品が無くても連射できます。部品のあった GameObject に残る Missing Script と、空の Udon Behaviour を外してください。`GunnerStream.HitOnce`・`HitKeep` は `GunnerController.HitOnce`・`HitKeep` になりました。
- Removed from `GunnerController`: the `stream` field and the public methods `_KeepCast`, `_CastPath`, `_CastDistance`, `_StreamRate`, `_StreamHitMode`, `_StreamHitInterval` and `_StreamHit`. `shotParticles` and `flightOn` are no longer public.
- `GunnerController` から、`stream` 欄と、公開メソッドの `_KeepCast`・`_CastPath`・`_CastDistance`・`_StreamRate`・`_StreamHitMode`・`_StreamHitInterval`・`_StreamHit` を削除しました。`shotParticles` と `flightOn` は public でなくなりました。
- `GunnerEmitter`: `pivot`, `linkBones`, `aimMaxAngle` and the bone limits (`boneYawMax`, `bonePitchUpMax`, `bonePitchDownMax`) are replaced by one list, Target Rotation Transform (`turns`, with a limit per row in `turnLimits`). Row 1 is the aim; rows 2 and on are the linked bones, tip to root. To move the old values, open **Tools > Gunner > Check Window** and press **Fix** on "The first row (aim) of Target Rotation Transform is empty" for each emitter. The old fields stay hidden until the next breaking version. A bone row has one limit, taken from the old yaw limit; up and down are no longer separate.
- `GunnerEmitter` の `pivot`・`linkBones`・`aimMaxAngle`・ボーンの上限(`boneYawMax`・`bonePitchUpMax`・`bonePitchDownMax`)を、Target Rotation Transform の一覧(`turns`。行ごとの可動域は `turnLimits`)1 つに置き換えました。1 行目が射出の向き、2 行目からが連動するボーン(先端 → 根元)です。古い値を移すには、**Tools > Gunner > Check Window** を開き、射出口ごとに「Target Rotation Transform の 1 行目(射出の向き)が空です」の「直す」を押してください。古い欄は隠れて残り、次に互換を切る版で消えます。ボーンの行の可動域は角度 1 つで、古い左右の上限の値が入ります。上下の区別は無くなりました。
- A limit of 0 no longer means 60; it means the row does not turn. New rows start at 60, and **Fix** turns an old aim limit of 0 into 60.
- 可動域の「0 なら 60」をやめました。0 は「回さない」です。新しい行の初期値は 60 で、移行の「直す」は古い可動域の 0 を 60 にします。
- The `GameObject > Gunner` menus (Add Gunner Rig, Add Emitter, Add Emitter At Body Part) and the **+ Add parent bone** button are removed. Add the components by hand (see "はじめての使い方" (Getting started) in README).
- `GameObject > Gunner` のメニュー(Add Gunner Rig、Add Emitter、Add Emitter At Body Part)と「+ 親のボーンを足す」ボタンを削除しました。部品は手で付けます(README の「はじめての使い方」を参照)。
- Removed public editor API: `GunnerController.DefaultAimLimit`, the `GunnerSetup` static methods (`RigFor`, `AttachRig`, `AddEmitter`, `Muzzles`, `Follow`, `EnsureStream`, `Parts`, `ExcludeLayer`), and `GunnerEditorUtil.AddUdon` and `UniqueChildName`.
- 公開していた API を削除しました: `GunnerController.DefaultAimLimit`、`GunnerSetup` の static メソッド(`RigFor`・`AttachRig`・`AddEmitter`・`Muzzles`・`Follow`・`EnsureStream`・`Parts`・`ExcludeLayer`)、`GunnerEditorUtil.AddUdon`・`UniqueChildName`。

### Changed / 変更

- To make an emitter follow a bone, add a VRC Position Constraint to the emitter's GameObject; the emitter can then be its own row 1. Existing VRC Parent Constraints still work. The checks and the inspector no longer look at VRC Parent Constraints.
- 射出口をボーンに付けるときは、射出口の GameObject に VRC Position Constraint を付けます。射出口自身を 1 行目にできます。既存の VRC Parent Constraint のままでも動きます。点検とインスペクターは、VRC Parent Constraint を見なくなりました。
- The Emitters, Receivers and Moving objects lists, and the Target Rotation Transform list, are now reorderable lists like the Sources of a VRC Constraint. The emitter list no longer has a foldout header or a count field. Lists cannot be edited while several objects are selected.
- 「射出口」「受け手」「動く物」と Target Rotation Transform の一覧を、VRC Constraint の Sources のような並べ替えられる一覧にしました。射出口の一覧の折りたたみ見出しと個数の欄は無くなりました。複数選択中は、一覧を編集できません。
- The `controller` field of `GunnerPickupInput` is now labelled Hand Controller.
- `GunnerPickupInput` の `controller` 欄の表示名を Hand Controller にしました。

## [0.17.0] - 2026-11-24

This version changes the type of `GunnerEmitter.streamCollide`, how emitters sharing a tip bone link their bones, and how the pre-fire clip plays. See Breaking below.

この版では、`GunnerEmitter.streamCollide` の型、同じ先端のボーンを持つ射出口の連動、撃つ前のクリップの流れ方が変わります。下の互換性のない変更を確かめてください。

Breaking: `GunnerEmitter.streamCollide` is now a `bool`. A script that sets it as an int must use `true` or `false`.

互換性のない変更です。`GunnerEmitter.streamCollide` が `bool` になりました。int で書いているスクリプトは、`true` か `false` に直してください。

Breaking: emitters sharing a tip bone now each use their own `linkBones` and bone settings. Values that were hidden before now take effect, so the motion may change.

互換性のない変更です。同じ先端のボーンを持つ射出口でも、`linkBones` とボーンの設定が射出口ごとに効くようになりました。これまで隠れていた値が効くので、動きが変わることがあります。

Breaking: the pre-fire clip now plays to its end after the shot, and `_FireWith` is ignored until it ends. Press **Sync Animator** on the rig again to update existing Animator Controllers.

互換性のない変更です。撃つ前のクリップは、撃った後も最後まで流れ、流れている間は `_FireWith` を受け付けません。既存の Animator Controller は、rig の「Animator にそろえる」を押し直してください。

### Added / 追加

- Selecting a `GunnerEmitter` now shows an arrow in the Scene view pointing in the direction it fires (the +Z of its Target Rotation Transform). The arrow is shown in the editor only.
- `GunnerEmitter` を選ぶと、シーンビューに射出方向(Target Rotation Transform の +Z)の矢印が出ます。エディターだけの表示です。

### Changed / 変更

- Emitters sharing a tip bone now each use their own `linkBones` and bone settings (`boneStrength` and the rest). The bones follow the lowest-numbered emitter in the aim set when they start to turn, and keep following it until they are back at rest. The inspector no longer shows "Same bone as emitter {0}"; every emitter shows its own settings. Values that were hidden before now take effect, so the motion may change. If you set `linkBones` and the bone settings only on the lowest-numbered emitter, as the old steps said, copy them to the other emitters that share the tip bone.
- 同じ先端のボーンを持つ射出口でも、`linkBones` とボーン連動の設定(`boneStrength` など)は射出口ごとに効くようになりました。ボーンは、回り始める時に狙う組に入っている番号の最も若い射出口に従い、休みへ戻るまでその射出口のままです。インスペクターの「射出口 {0} と同じボーンです」の表示はなくなり、どの射出口にも設定の欄が出ます。これまで隠れていた射出口の値が効くので、動きが変わることがあります。古い手順のとおり、番号の最も若い射出口だけに `linkBones` とボーンの設定を入れていた場合は、同じ先端のボーンを持つほかの射出口にも写してください。
- The pre-fire clip now plays to its end, and waits for `GunnerPre<n>` to be lowered, before moving to the post-fire clip (or rest); the part after the Animation Event is the delay before returning. Put the `_AnimFire` Animation Event in the middle of the clip: with no event, or with the event on the last frame, the clip leaves one clip length late, and rapid fire with the event on the last frame gets stuck until you stop firing. Press **Sync Animator** on the rig again to update existing Animator Controllers.
- 撃つ前のクリップは、撃った後も最後まで流れ、`GunnerPre<n>` が下りるのを待ってから、後のクリップ(無ければ休み)へ移ります。Animation Event より後ろの部分が、戻るまでの遅延になります。`_AnimFire` の Animation Event は、クリップの途中に置いてください。Event が無い、または最終フレームにあると、クリップ1本分遅れて抜けます。最終フレームにあるクリップで連射すると、撃つのを止めるまで詰まります。既存の Animator Controller は、rig の「Animator にそろえる」を押し直すと反映されます。
- The emitter list in the `GunnerRig` inspector is now a reorderable list (drag to reorder; + adds an empty row, - removes the selected row). The + button no longer creates an emitter GameObject, and the "no emitter" check no longer has a Fix button. Reordering changes the emitter numbers, so press **Sync Animator** again and update `useEmitters` on `GunnerHandController` and `emitterSwitches` and `firePayloads` on `GunnerAutoAim`. Existing scenes and values are unchanged.
- `GunnerRig` のインスペクターの射出口の一覧を、ドラッグで並べ替えられるリストにしました(「+」で空の欄を足し、「-」で選んだ行を外します)。「+」は射出口の GameObject を作らなくなり、射出口が0件の点検の「直す」ボタンも無くなりました。並べ替えると射出口の番号が変わるので、「Animator にそろえる」を押し直し、`GunnerHandController` の `useEmitters` と `GunnerAutoAim` の `emitterSwitches`・`firePayloads` も直してください。既存のシーンと値は変わりません。
- Checks that have no fix no longer show a disabled Fix button.
- 直し方のない点検には、押せない「直す」ボタンを出さなくなりました。
- The `GunnerEmitter` field `pivot` is now labelled "Target Rotation Transform" in the inspector and in the checks (the field itself is unchanged).
- `GunnerEmitter` の `pivot` の表示名と点検の文言を「Target Rotation Transform」にしました(欄そのものは変わりません)。
- `GunnerAutoAim` now keeps the aim and the linked bones until the pre-fire clip ends, not only until the shot. A clip longer than `fireInterval` delays the next shot until it ends, so the actual interval is the clip length plus about 0.1 s. Press **Sync Animator** again; the rig's checks warn until you do.
- `GunnerAutoAim` は、狙いと連動するボーンを、撃った時ではなく撃つ前のクリップが終わるまで保つようになりました。クリップが `fireInterval` より長いと、次の弾はクリップが終わるまで待つので、実際の間隔は「クリップの長さ + 約0.1秒」になります。「Animator にそろえる」を押し直してください。押し直すまで、点検が警告を出します。
- While a pre-fire clip plays, `_FireWith` on that rig is ignored until the clip ends (before, only until the Animation Event). This applies to every caller, including `GunnerHandController`, not only `GunnerAutoAim`. A clip whose `_AnimFire` does not arrive now gives up when the clip ends instead of after 3 seconds.
- 撃つ前のクリップが流れている間は、その rig への `_FireWith` は、クリップが終わるまで受け付けません(これまでは Animation Event まで)。`GunnerAutoAim` だけでなく、`GunnerHandController` など、呼ぶ側すべてに効きます。`_AnimFire` が来ない時は、3秒後ではなく、クリップが終わった時にやめます。
- Each emitter now plays its own `postFireClip`, also when it shares its `preFireClip` with other emitters (before, the lowest-numbered emitter's clip was used). The pre-fire state is entered from Any State, so a new shot cuts the previous post-fire clip short. Press **Sync Animator** on the rig again; the rig's checks warn until you do.
- 同じ `preFireClip` を持つ射出口でも、`postFireClip` は射出口ごとに流れるようになりました(これまでは番号の最も若い射出口のもの)。撃つ前の状態へは Any State から入るので、新しく撃つと、前の撃った後のクリップは途中で切れます。rig の「Animator にそろえる」を押し直してください。押し直すまで、点検が警告を出します。
- The child GameObject that `GunnerSetup` creates under each new emitter, and the one in the sample `Prefab/GunnerRig.prefab`, is now named `Target Rotation Transform` (was `Pivot`), matching the `GunnerEmitter` field label. Existing scenes keep their old names; only emitters made from now on are named differently.
- `GunnerSetup` が射出口の下に作る子 GameObject と、サンプルの `Prefab/GunnerRig.prefab` の中の子 GameObject の名前を、`GunnerEmitter` の欄の表示名にそろえて `Target Rotation Transform`(以前は `Pivot`)にしました。既存のシーンの名前は変わりません。新しく作る射出口の名前だけが変わります。
- The "Edit in scene" toggle on `GunnerRig` is removed. Select an emitter to see and edit its handles in the Scene view; the rig no longer draws the handles of all its emitters.
- `GunnerRig` の「シーンで編集」のトグルを消しました。射出口を選ぶと、シーンビューに編集用のハンドルが出ます。rig を選んでも、全射出口のハンドルは出なくなりました。
- `GunnerEmitter.streamCollide` is now a `bool` (default on), shown as a checkbox. Saved values 0 and 1 load as off and on. If a script sets it as an int, change it to `true` or `false`.
- `GunnerEmitter.streamCollide` を `bool`(既定はオン)にし、チェックボックスで表示するようにしました。保存済みの 0 と 1 は、オフとオンとして読まれます。int で書いているスクリプトは、`true` か `false` に直してください。

### Fixed / 修正

- Aiming with an emitter that shares its tip bone with a lower-numbered emitter (for example when `GunnerAutoAim` picks it) no longer leaves the bones still.
- 同じ先端のボーンを持つ射出口のうち、番号の最も若いもの以外で狙うと(`GunnerAutoAim` が別の射出口を選んだ時など)、ボーンが回らなかった不具合を直しました。

## [0.16.0] - 2026-11-22

This version includes the breaking changes below (#30, including the removal of `streamJoin`) and raises the required Unity to 6000.0.67f1.

この版には、下の互換性のない変更(#30。`streamJoin` の削除を含む)が入っています。また、必要な Unity を 6000.0.67f1 に上げました。

Breaking: the value in `GunnerAutoAim.recheckInterval` is lost on update, and nothing replaces it. Only the players' feet are checked now, so make sure each box contains the feet and extends below the floor.

互換性のない変更です。`GunnerAutoAim` の `recheckInterval` の値は、更新すると失われます。代わりの欄はありません。足元だけを調べるようになったので、箱が足元を含み、底が床より下まであるかを確かめてください。

Breaking: a stream set to Joined line (the old `streamJoin` default) is no longer joined after the update if **Trails > Mode** is set to Particles, the default. To join it, set **Trails > Mode** to Ribbon.

互換性のない変更です。「線につなぐ」(旧 `streamJoin` の既定)だった連射は、**Trails > Mode** が既定の Particles のままだと、更新後はつながらなくなります。つなぐには **Trails > Mode** を Ribbon にしてください。

Breaking: `GunnerAutoAim.emitterMask` is replaced by `emitterSwitches`. The value in it is lost on update.

互換性のない変更です。`GunnerAutoAim` の `emitterMask` を `emitterSwitches` に置き換えました。この欄の値は、更新すると失われます。

### Breaking changes / 互換性のない変更

- `GunnerAutoAim.recheckInterval` is removed.
- `GunnerAutoAim` の `recheckInterval` を削除しました。
- `GunnerEmitter.streamJoin` is removed. The stream is joined only when the emitter's particle system has Trails on and **Mode** set to Ribbon.
- `GunnerEmitter.streamJoin` を削除しました。連射がつながるのは、射出口のパーティクルの Trails が ON で **Mode** が Ribbon のときだけです。
- `GunnerStream.span` is removed.
- `GunnerStream.span` を削除しました。
- Removed: `GunnerStream.JoinParticles`, `GunnerStream.JoinLine`, `GunnerRig._StreamJoin` and `GunnerStream._PreSimulate`. `_StepMasked` now returns void.
- 削除: `GunnerStream.JoinParticles`、`GunnerStream.JoinLine`、`GunnerRig._StreamJoin`、`GunnerStream._PreSimulate`。`_StepMasked` の戻り値は void になりました。
- `GunnerAutoAim.emitterMask` is replaced by `emitterSwitches`.
- `GunnerAutoAim` の `emitterMask` を `emitterSwitches` に置き換えました。
- With `fireAnimator` set, an emitter without `preFireClip` now shoots at once instead of waiting for `_AnimFire`. If you built the pre-fire layers by hand, set the clips on the emitters and press **Sync Animator**. Once generated, delete your hand-made layers that use the same parameters, or they run twice.
- `fireAnimator` を入れていても、`preFireClip` が空の射出口は `_AnimFire` を待たずにすぐ撃つようになりました。撃つ前のレイヤーを手で作っていた場合は、射出口にクリップを入れて「Animator にそろえる」を押してください。ボタンで生成したら、同じパラメーターを使う手作りのレイヤーは消してください(二重に動くため)。

### Added / 追加

- `GunnerEmitter.preFireClip` / `postFireClip`, and **Sync Animator** on the rig's inspector. It rebuilds the layers named `Gunner_*` and the parameters `GunnerPre*` in the `fireAnimator`'s Animator Controller from these clips (one layer per pre-fire clip). Each layer gets an Avatar Mask of the objects its clips animate, stored inside the controller. Other layers and parameters are left alone. The `Gunner_` layers go back where the first one was, so keep them together to keep their place among your layers. One Undo reverts a press for one rig.
- `GunnerEmitter.preFireClip` / `postFireClip` と、rig のインスペクターの「Animator にそろえる」。`fireAnimator` の Animator Controller に、これらのクリップから `Gunner_*` のレイヤーと `GunnerPre*` のパラメーターを作り直します(撃つ前のクリップ1つにつきレイヤー1枚)。各レイヤーには、クリップが動かす物だけの Avatar Mask を付け、Controller の中に保存します。ほかのレイヤーとパラメーターには触りません。`Gunner_` のレイヤーは、最初の1枚があった所にまとめて戻るので、一続きに置いておけば、ほかのレイヤーとの上下は変わりません。1回の Undo で、rig 1つぶん押す前に戻ります。
- Checks: the Animator does not match the emitters' clips (press Sync Animator again), and a pre-fire clip without the `_AnimFire` event.
- 点検: Animator が射出口のクリップと合っていないとき(押し直しが要る)、撃つ前のクリップに `_AnimFire` の Event が無いとき。

### Changed / 変更

- Required Unity is now 6000.0.67f1 (`package.json`: `unity` 6000.0, `unityRelease` 67f1), matching the VRChat Open Beta.
- 必要な Unity を 6000.0.67f1 にしました(`package.json` の `unity` は 6000.0、`unityRelease` は 67f1)。VRChat の Open Beta に合わせています。
- Width over Trail applies to the whole line. A stream started again soon after it stopped joins the previous line.
- Width over Trail は線全体に掛かります。止めてすぐ撃ち直すと、前の線とつながります。
- `GunnerAutoAim` no longer keeps a list of players from trigger events. On each aim it checks every player and targets those whose feet are inside the box. A player whose body touches the box edge but whose feet are outside is no longer targeted. Only the BoxCollider's Center and Size are read, so it can be disabled. Disable it: an enabled BoxCollider that is not a trigger stops players.
- `GunnerAutoAim` は、トリガーの知らせから範囲内の一覧を持つのをやめました。狙うたびに全員を調べ、足元が箱の中にいる人を狙います。体が箱の縁に触れていても足元が外なら、狙わなくなります。BoxCollider からは Center と Size だけを読むので、無効にしてかまいません。有効で Is Trigger でない BoxCollider はプレイヤーを止めるので、無効にしてください。
- `GunnerAutoAim.emitterMask` is replaced by `emitterSwitches`, one mark GameObject per emitter. An emitter whose mark is inactive is not used, so a switch can choose the emitters by turning marks on and off. Empty slots are always used. Leave it empty to use all emitters, as -1 did.
- `GunnerAutoAim` の `emitterMask` を、射出口ごとの印の GameObject の配列 `emitterSwitches` に置き換えました。印が無効な射出口は使いません。スイッチで印を切り替えると、使う射出口を選べます。空の所は常に使います。配列が空なら、全部使います(旧 -1 と同じ)。

### Fixed / 修正

- Check Window no longer warns "The player can walk while shooting" when `GunnerMoveHold` is not set. Walking while shooting is the normal case, and `GunnerMoveHold` stays optional.
- `GunnerMoveHold` が未設定でも、Check Window は「撃つ間も歩けます」と警告しません。撃ちながら歩けるのが普通の使い方で、`GunnerMoveHold` は任意の部品のままです。

## [0.15.0] - 2026-11-20

Breaking: the rig's per-emitter arrays are replaced by one `GunnerEmitter` component per emitter. Values in the old arrays are lost on update.

互換性のない変更です。rig の射出口ごとの配列を、射出口1つにつき部品 `GunnerEmitter` 1つに置き換えました。古い配列の値は、更新すると失われます。

### Breaking changes / 互換性のない変更

- `GunnerRig` loses `emitters`, `shotParticles`, `linkBones`, `linkExtraBones`, `linkExtraEmitter` and every other per-emitter array. Each emitter is a `GunnerEmitter` with the same fields in the singular (`pivot` replaces the emitter Transform). List them in the rig's `muzzles`; the order gives the emitter numbers.
- `GunnerRig` から、`emitters`、`shotParticles`、`linkBones`、`linkExtraBones`、`linkExtraEmitter` と、そのほかの射出口ごとの配列を削除しました。射出口は1つずつ `GunnerEmitter` になり、欄の名前は単数形です(射出口の Transform は `pivot` に入れます)。rig の `muzzles` に並べ、その順が射出口の番号になります。
- Linked bones are one list per emitter, `GunnerEmitter.linkBones`, from root to tip. An empty list no longer falls back to the emitter's parent, and the emitter need not be under the tip bone. To keep a link that used the emitter's parent as the tip, put that bone in `linkBones`.
- 連動ボーンは、射出口ごとの1つの一覧 `GunnerEmitter.linkBones`(根元 → 先端)にまとめました。空のとき射出口の親を使うことはなくなり、射出口が先端のボーンの下にある必要もありません。射出口の親を先端として連動していた場合は、そのボーンを `linkBones` に入れてください。
- `GunnerSetup.AddEmitter` returns the new `GunnerEmitter`; its second parameter is the bone to follow (`null` = none).
- `GunnerSetup.AddEmitter` は作った `GunnerEmitter` を返し、2つ目の引数は追従するボーン(`null` なら追従しません)です。
- `GunnerSetup.RigFor`: with no `GunnerRig` on the object or its parents, it uses the nearest Animator (the object itself included) and returns the first rig under it. With several rigs under one Animator, the first one is used.
- `GunnerSetup.RigFor` は、自身か親に `GunnerRig` が無いとき、最も近い Animator(自身を含む)の下で最初に見つかった rig を返します。同じ Animator の下に rig が複数あるときは、最初の1つです。

### Added / 追加

- `GunnerEmitter` inspector and Scene view handles. The rig's inspector lists the emitters; **+ Add emitter** makes one (it follows no bone), and **Remove** only takes it off the list.
- `GunnerEmitter` のインスペクターとシーンビューのハンドル。rig のインスペクターは射出口を一覧にし、「+ 射出口を足す」で作り(ボーンには追従しません)、「外す」は一覧から外すだけです。
- Emitters are made at `rig/muzzles/<name>` with a child `Pivot` (the `pivot`, the part the aim turns). **Add Emitter** on a bone and **Add Emitter At Body Part** add a VRC Parent Constraint that follows the bone, with the pose at that time as the offset. **Add Emitter** also accepts a bone in an armature that sits next to the rig under the same Animator.
- 射出口は `rig/muzzles/<名前>` と子 `Pivot`(`pivot`。狙いで回す部分)として作ります。ボーンの上で使う「Add Emitter」と「Add Emitter At Body Part」は、そのボーンに追従する VRC Parent Constraint を付け、そのときの姿勢を Offset にします。「Add Emitter」は、同じ Animator の下で rig と並ぶ Armature のボーンも使えます。
- Do not use a Transform with a constraint as the `pivot`; the constraint overwrites the aim.
- Constraint の付いた Transform は `pivot` にしないでください。狙いを Constraint が上書きします。
- With `linkBones` empty, **+ Add parent bone** on the `GunnerEmitter` inspector adds the bone its VRC Parent Constraint follows.
- `linkBones` が空のとき、`GunnerEmitter` のインスペクターの「+ 親のボーンを足す」は、VRC Parent Constraint の追従先のボーンを入れます。
- In Play mode in the editor, a change on a `GunnerEmitter` takes effect at once for single shots, sounds, `castRadius` and the like. The values the stream (`GunnerStream`) reads, the fire mode, `streamCollide`, `linkBones` and the rest pose apply from the next Play. `pivot` and `shotParticle` change for single shots at once, but the stream and the rest pose use the old ones until the next Play. To be sure, Play again.
- エディターの Play 中にインスペクターで値を変えると、単発の発射、音、`castRadius` などはすぐ変わります。連射(`GunnerStream`)が読む値、撃ち方、`streamCollide`、`linkBones`、休みの姿勢は、次の Play から効きます。`pivot` と `shotParticle` は単発だけ先に変わり、連射と休みの姿勢は次の Play からです。確実に確かめるときは、Play し直してください。
- Checks: no `pivot`; a `GunnerEmitter` in no rig's list; the `pivot` is not under the tip bone and there is no VRC Parent Constraint; a VRC Parent Constraint with an empty source.
- 点検の追加: `pivot` が空、どの rig の一覧にもない `GunnerEmitter`、`pivot` が先端のボーンの下になく VRC Parent Constraint もない、Source が空の VRC Parent Constraint。

### Removed / 削除

- The checks for per-emitter array lengths.
- 射出口ごとの配列の長さの点検を削除しました。

### Migration / 入れ直しの手順

1. Before updating, note each emitter's values on its card in the rig's inspector, including the linked bones.
2. After updating, for each emitter make `muzzles/<name>` under the rig at the emitter's world pose and add a `GunnerEmitter`. If the emitter was under a bone, add a VRC Parent Constraint there, set its source to that bone and press **Activate**. Move the old emitter GameObject under it keeping its world pose, set it as `pivot`, and enter the values again.
3. If the emitter was a descendant of its tip bone, list `linkBones` from root to tip, ending with that old tip bone (if the tip field was empty and the emitter's parent was a bone under the rig, not the rig itself, end with that parent). Otherwise it was not linked: leave `linkBones` empty.
4. Add the `GunnerEmitter`s to the rig's `muzzles` in the old order so the emitter numbers stay the same.
5. Open **Tools > Gunner > Check Window** and fix what it lists.

1. 更新の前に、rig のインスペクターで、射出口ごとのカードの値(連動ボーンを含む)を控えます。
2. 更新した後、射出口ごとに rig の下へ `muzzles/<名前>` を射出口と同じワールドの姿勢で作り、`GunnerEmitter` を付けます。射出口がボーンの下にあった場合は、そこに VRC Parent Constraint も付け、Source にそのボーンを入れて「Activate」を押します。古い射出口の GameObject を、ワールドの姿勢を保ったままその下へ移して `pivot` に入れ、控えた値を入れ直します。
3. 射出口が先端のボーンの子孫だった場合は、`linkBones` に根元から先端の順に並べ、最後に更新前の先端のボーンを入れます(先端の欄が空で、射出口の親が rig の下のボーン(rig 自身は除く)だった場合は、その親を最後に入れます)。子孫でなかった射出口は連動していなかったので、`linkBones` は空のままにします。
4. rig の `muzzles` に、前と同じ順で `GunnerEmitter` を入れます(射出口の番号を変えないため)。
5. **Tools > Gunner > Check Window** を開き、出た項目を直します。

## [0.14.0] - 2026-11-20

Breaking: `GunnerAutoAim.switchWait` is removed. The value in it is lost on update.

互換性のない変更です。`GunnerAutoAim` の `switchWait` を削除しました。この欄の値は、更新すると失われます。

### Breaking changes / 互換性のない変更

- `switchWait` is removed. `GunnerAutoAim` now aims only just before it shoots, so it no longer holds an emitter between shots.
- `switchWait` を削除しました。`GunnerAutoAim` は撃つ直前にだけ狙うようになり、撃つ合間に射出口を保つことがなくなりました。

### Added / 追加

- `GunnerAutoAim.emitterMask`: the emitters it may aim with (bit i = emitter i, -1 = all). With no emitter in the set, it does not shoot.
- `GunnerAutoAim.emitterMask`: 狙わせる射出口の組です(ビット i = 射出口 i、-1 = 全部)。組に入る射出口がなければ撃ちません。

### Changed / 変更

- `GunnerAutoAim` starts aiming one or two ticks (`interval` each) before each shot (one every `fireInterval`), so the bones have time to turn, then shoots. Between shots the emitters return to rest. The aim is kept while the pre-fire animation plays.
- `GunnerAutoAim` は、`fireInterval` ごとに撃つ、その `interval` 秒の1〜2回前から狙い始め、ボーンが向く時間を取ってから撃ちます。撃つ合間は、射出口が休みの向きへ戻ります。撃つ前アニメの間は、狙いを保ちます。

## [0.13.0] - 2026-11-20

Breaking: `GunnerRig.fireMode` is replaced by the per-emitter `fireModes`. The value in `fireMode` is lost on update.

互換性のない変更です。`GunnerRig` の `fireMode` を、射出口ごとの `fireModes` に置き換えました。`fireMode` の値は、更新すると失われます。

### Breaking changes / 互換性のない変更

- `fireMode` is removed. Set the fire mode (Single or Stream) on each emitter card (`fireModes`, empty = Single). If a rig had `fireMode` set to Stream, set Stream on every card. A rig left on Single needs no change.
- `TriggerDown()` starts the stream on the Stream emitters and fires the Single emitters once, and `TriggerUp()` stops the stream. The hand controller does the same. With `emitter` set to one emitter, it uses that emitter's fire mode, and while held the aim set is that emitter only (`useEmitters` is ignored).
- `Fire()` and `_FireWith(-1, payload)` fire only the Single emitters in the aim set. `_FireWith(emitter, payload)` with an emitter number still fires that emitter, whatever its fire mode. `_FireVolley()` is unchanged.
- A stream comes out only of the Stream emitters in the aim set. With no Stream emitter in the aim set, `StartStream()` does nothing: the stream does not start, nothing is synced and `_OnFire` is not called.
- The hand-held ball (`GunnerHandController`) now aims at the point straight ahead of the ball (as far as the emitter's range, at least 1 m), using `_SetAimTarget` like `GunnerAutoAim`. Stick aiming is removed: `GunnerStickAim`, `GunnerHandController.aim`, `GunnerPickupInput.desktopStick` / `invertVertical`, and `GunnerRig._SetAimAngles`. The package's ball prefab and sample scene are updated. Remove the GunnerStickAim component left on balls you placed in your own scenes (it shows as a missing script).
- The aim is now synced when the aim point moves more than 0.87% of its distance from the rig (about 0.5 degrees seen from the rig; before: more than 0.05 m). This keeps the hand-held ball's small hand movements from being sent all the time.
- On links whose aim limit is over 90 degrees, the bones now follow the hand-held ball with the axis-and-angle form instead of yaw and pitch, the same as for `GunnerAutoAim`.
- **Place Hand Controller** is removed from the `GunnerRig` inspector and the `GameObject/Gunner` menu (`GunnerSetup.PlaceHand` too). The ball components and the sample prefab stay, so the ball can still be used for debugging.
- `fireMode` を削除しました。撃ち方(単発・連射)は、射出口のカードの `fireModes` で決めます(空なら単発)。`fireMode` を連射にしていた rig は、すべてのカードで連射にしてください。単発のままの rig は、変更する必要はありません。
- `TriggerDown()` を呼ぶと、連射の射出口で連射を始め、単発の射出口で1回撃ちます。`TriggerUp()` は連射を止めます。手に持つ球(`GunnerHandController`)も同じように撃ちます。`emitter` に射出口の番号を入れた球は、その射出口の撃ち方で撃ちます。持っている間は、狙う射出口の組をその射出口だけにし、`useEmitters` は使いません。
- `Fire()` と `_FireWith(-1, payload)` は、狙う射出口の組のうち、単発の射出口だけから撃ちます。`_FireWith(emitter, payload)` に射出口の番号を渡したときは、これまでどおり、撃ち方に関係なくその射出口で撃ちます。`_FireVolley()` は変わりません。
- 連射は、狙う射出口の組のうち、連射の射出口だけから出ます。狙う射出口の組に連射の射出口がない場合は、`StartStream()` を呼んでも連射は始まりません。同期も `_OnFire` の呼び出しも行われません。
- `GunnerRig` のインスペクタと `GameObject/Gunner` メニューから **操作用の球を置く**(Place Hand Controller)を削除しました。`GunnerSetup.PlaceHand` も削除しました。操作用の球はデバッグ用として引き続き使えるよう、球のコンポーネントとサンプルのプレハブは残しています。
- 手に持つ球(`GunnerHandController`)は、正面方向に射出口の射程(1 m 以上)だけ離れた点を狙うようにしました。`GunnerAutoAim` と同じく `_SetAimTarget` を使うようにしました。スティックで狙う機能は削除しました。これに伴い、`GunnerStickAim`、`GunnerHandController.aim`、`GunnerPickupInput.desktopStick` / `invertVertical`、`GunnerRig._SetAimAngles` を削除しました。パッケージの球のプレハブとサンプルのシーンは修正済みです。自分のシーンに置いた球に残った `GunnerStickAim` のコンポーネントは、見つからないスクリプト(Missing Script)として表示されるため、手動で削除してください。
- 狙いを送る条件を、「狙う点が 0.05 m を超えて動いたとき」から「狙う点が rig からの距離の 0.87%(rig から見て約 0.5 度に相当)を超えて動いたとき」に変えました。球を持つ手の細かな揺れによって、送信が頻繁に発生するのを防ぐためです。
- 狙える角度が 90 度を超える連動では、手に持つ球で狙うときのボーンの追従の計算を、左右・上下ではなく、軸と角度で行うようにしました(`GunnerAutoAim` と同じです)。

## [0.12.0] - 2026-11-20

Breaking: four `GunnerRig` fields are removed (see "Breaking changes"). Values in them are lost on update.

互換性のない変更です。`GunnerRig` の欄を4つ削除しました(詳細は下の「互換性のない変更」を参照)。これらの欄の値は、更新すると失われます。

### Breaking changes / 互換性のない変更

- `hitPlayers` and `excludeOwner` are removed. Shots always hit players, including the rig's owner, and `GunnerAutoAim` can target the owner. A rig that had `hitPlayers` off or `excludeOwner` on now behaves differently. `excludeOwner` was on by default, including in the package prefab, so rigs placed from the prefab are affected: shots fired from near the shooter (a held object, the shooter's own bones) can now hit the shooter, and there is no way to turn this off.
- `aimMaxAngle` is removed. Set the aim limit on each emitter card (`aimMaxAngles`). An empty or 0 value means 60 degrees. If a rig had `aimMaxAngle` other than 60, enter that value on each card whose aim limit was empty or 0. The hand-held ball's stick aim is now limited by each emitter's aim limit too (before, by `aimMaxAngle`), so a card set above 60 lets the stick turn further.
- `streamCollide` is removed. Set stream collision on each emitter card (`streamCollides`, empty = On). If a rig had `streamCollide` off, set it to Off on every card.
- `hitPlayers` と `excludeOwner` を削除しました。弾は、rig の持ち主も含めて、常に人に当たります。`GunnerAutoAim` も持ち主を狙います。`hitPlayers` を切っていた rig や、`excludeOwner` を入れていた rig は、動きが変わります。`excludeOwner` は既定で入っていて、パッケージのプレハブでも入っていたので、プレハブから置いた rig も動きが変わります。撃つ人の近く(手に持つ物や自分のボーンなど)から出る弾は、撃った本人にも当たるようになり、これを切る方法はありません。
- `aimMaxAngle` を削除しました。可動域は、射出口のカードの `aimMaxAngles` で決めます。空または 0 なら 60 度です。`aimMaxAngle` を 60 以外にしていた rig は、可動域が空または 0 だったカードに、その値を入れ直してください。手に持つ球のスティックで狙える範囲も、射出口ごとの可動域で決まるようになりました(以前は `aimMaxAngle` でした)。カードの可動域を 60 より大きく設定すると、スティックでも最大でその角度まで回せるようになります。
- `streamCollide` を削除しました。連射の当たり判定は、射出口のカードの `streamCollides` で決めます(空なら「記録する」)。`streamCollide` を切っていた rig は、すべてのカードで「記録しない」にしてください。

### Added / 追加

- Each emitter card takes a fire clip and an impact clip (`fireClips`, `impactClips`). When the rig plays a sound, it puts the clip on the source first; empty = the clip already on the source (with a source shared by several emitters, the clip put on it last).
- 射出口のカードに、発射音と着弾音のクリップの欄(`fireClips`、`impactClips`)を足しました。rig が鳴らすときに、そのクリップを音源に入れます。空なら、音源に入っているクリップを鳴らします(音源を複数の射出口で共有していると、最後に入れたクリップが鳴ります)。

### Changed / 変更

- `GunnerRig` inspector: **+ Add parent bone** is above the bone list, which is drawn in one frame with labelled rows. **Remove** and its note are at the bottom of each card. Some field names now say what their values mean (for example, "0 = no limit" on **Maximum speed**), and **Place hand controller** has a tooltip. The **Stream** section is gone: `stream` is under **Shooting**, and stream collision is on the cards. Text in the inspector says "ボーン" instead of "骨" in Japanese.
- In the Scene view, the aim limit handle now appears on every emitter and edits that emitter's `aimMaxAngles` value (before, only emitter 0).
- `GunnerRig` のインスペクタ: **+ 親のボーンを足す** をボーンの一覧の上に移し、一覧を1つの枠で囲んで、各行に名前を付けました。**外す** とその注意書きは、各カードの下に移しました。いくつかの欄の名前に値の意味を書き足し(例: **最高の速さ** に「0 = 上限なし」)、**操作用の球を置く** に説明を付けました。「連射」の節をなくし、`stream` は「射撃」の節へ、連射の当たり判定は各カードへ移しました。インスペクタの文言の「骨」を「ボーン」にそろえました。
- シーンビューの可動域のハンドルを、すべての射出口に出し、各射出口の `aimMaxAngles` の値を変えられるようにしました(以前は射出口0だけでした)。

### Fixed / 修正

- The fire sound at the start of a stream now plays from the first emitter in the aim set (`_SetAimEmitters`) that has a fire sound source, on every device. If no emitter in the aim set has one, no sound plays (before, the first emitter with a fire sound source played it, whatever the set).
- 連射を始めたときの発射音を、狙う射出口の組(`_SetAimEmitters`)のうち、発射音の音源がある先頭の射出口で鳴らすようにしました。どの端末でも同じ射出口で鳴ります。組の中に発射音の音源がある射出口がなければ、音は鳴りません(以前は、組と関係なく、発射音の音源がある先頭の射出口で鳴っていました)。

## [0.11.0] - 2026-11-20

Breaking: most `GunnerRig` fields move to the emitter cards, and the sounds move to AudioSources. Values in the removed fields are lost on update.

互換性のない変更です。`GunnerRig` の欄の多くを射出口のカードへ移し、音は AudioSource で決める形にしました。削除した欄の値は、更新すると失われます。

To update from 0.10.0: before updating, note each rig's values for the fields under "Removed". After updating, set them again as listed there. A card field left empty uses the old default, so only values that differ from the default need to be entered. A value on one card does not apply to the other emitters, except the bone link values of emitters that share a lead bone (the lowest-numbered card's values apply to all of them).

0.10.0 からの更新の手順: 更新の前に、下の「削除」に挙げた欄の値を rig ごとに控えてください。更新した後に、各項目に書いた移し先へ入れ直してください。カードの欄は、空なら以前の既定値で動くので、入れ直すのは既定値と違う値だけで済みます。1枚のカードに入れた値は、ほかの射出口には反映されません。ただし、同じ先頭の骨を使う射出口のボーン連動の値は例外として、番号の最も若いカードの値がすべての射出口に反映されます。

- Fire sound sources play where they are; place each one near its emitter. Impact sound sources are moved to the hit point; place them outside the rig (for example under `GunnerRig/Parts`), not under a linked bone.
- Shots now hit the layers in each emitter particle system's **Collision > Collides With**. Unity's default includes Ignore Raycast, while the old `hitMask` default left it out. To keep the old behaviour, untick Ignore Raycast there (and any layer you had removed from `hitMask`). An emitter without a particle system no longer hits objects (whether it hits players still follows `hitPlayers`); give it a particle system if it should hit objects.
- When emitters share a lead bone, enter the bone link values on the lowest-numbered card; the other cards do not show them. When that card changes (you remove it, or change its lead bone), the new lowest-numbered card's values are used.
- 発射音の音源は、置いた場所で鳴ります。各射出口の近くに置いてください。着弾音の音源は、rig が当たった点へ動かして鳴らします。そのため、連動ボーンの子ではなく、rig の外(例: `GunnerRig/Parts` の下)に置いてください。
- 弾が当たるレイヤーは、射出口のパーティクルの **Collision > Collides With** で決まります。Unity の既定では Ignore Raycast が含まれますが、以前の `hitMask` の既定では含まれていませんでした。今までと同じにするには、Collides With で Ignore Raycast を外してください(`hitMask` で外していたレイヤーも外してください)。パーティクルを入れていない射出口の弾は、物に当たらなくなりました(人に当たるかどうかは、今までどおり `hitPlayers` に従います)。弾を物に当てたい射出口には、パーティクルを入れてください。
- 同じ先頭の骨を使う射出口が複数あるときは、ボーン連動の値を、番号の最も若いカードに入れてください。ほかのカードには、その欄が表示されません。そのカードが変わると(カードを外す、先頭の骨を付け替えるなど)、新たに番号が最も若くなったカードの値が使われます。

### Breaking changes / 互換性のない変更

- Each emitter card takes one fire sound source and one impact sound source (`fireSources`, `impactSources`). The clip, volume, pitch and range are set on those AudioSources. A source plays one sound at a time; the next sound restarts it. Impact particles now show whatever is hit.
- Shot speed, range, shot radius, the stream rate, look, hit mode and hit interval, the sound min intervals and the bone link values are set per emitter on its card (`shotSpeeds`, `maxRanges`, `castRadii`, `streamRates`, `streamJoins`, `streamHitModes`, `streamHitIntervals`, `fireMinIntervals`, `impactMinIntervals`, `boneStrengths`, `boneYawMaxes`, `bonePitchUpMaxes`, `bonePitchDownMaxes`, `boneSmooths`, `boneMinSpeeds`, `boneMaxSpeeds`). Empty = the old default, except the min intervals, which default to 0.
- Shots hit the layers in each emitter particle system's **Collision > Collides With**, even when the Collision module is off. An emitter without a particle system hits no layers (it can still hit players).
- The public Editor API `GunnerValueSchemas.Register` is removed with the JSON feature.
- 射出口のカードに、発射音と着弾音の音源(`fireSources`、`impactSources`)を1つずつ割り当てる形にしました。クリップ・音量・音の高さ・聞こえる距離は、その AudioSource で決めます。1つの音源は一度に1つの音を鳴らし、次の音が来ると最初から鳴らし直します。着弾パーティクルは、当たった相手によらず出ます。
- 弾の速さ・射程・弾の半径、連射の量・見た目・当たり方・当たりの間隔、音の最短間隔、ボーン連動の値を、射出口のカードで決める形にしました(`shotSpeeds`、`maxRanges`、`castRadii`、`streamRates`、`streamJoins`、`streamHitModes`、`streamHitIntervals`、`fireMinIntervals`、`impactMinIntervals`、`boneStrengths`、`boneYawMaxes`、`bonePitchUpMaxes`、`bonePitchDownMaxes`、`boneSmooths`、`boneMinSpeeds`、`boneMaxSpeeds`)。空の欄は以前の既定値で動きます。ただし、最短間隔の既定値は 0 です。
- 弾が当たるレイヤーは、射出口のパーティクルの **Collision > Collides With** で決まります。Collision モジュールを無効にしていても、この値を使います。パーティクルを入れていない射出口の弾は、どのレイヤーにも当たりません(ただし、人には当たります)。
- JSON の機能とともに、Editor の公開 API `GunnerValueSchemas.Register` を削除しました。

### Changed / 変更

- `GunnerRig` inspector: each emitter card and each linked bone has its own frame. Add emitters with **+ Add emitter** below the cards and remove one with **Remove** on its card. Add bones with **+ Add parent bone** below the bone list and remove one with **-** on its row. Units are shown in the field names. The bone link values are under **Link settings** on the card.
- Shot particle systems made by the editor tools leave out layers 2 (Ignore Raycast) and 13 (the hand ball) in **Collides With**. The sample scene uses the new per-emitter fields, and its Shot particles also leave out the same layers. The prefab's Shot particles leave out only layer 2 (Ignore Raycast).
- `GunnerRig` のインスペクタ: 射出口のカードと連動ボーンを、1つずつ枠で囲みました。射出口はカードの下の **+ 射出口を足す** で足し、各カードの **外す** で外します。骨は、一覧の下の **+ 親の骨を足す** で足し、各行の **-** で外します。欄の名前に単位を付けました。ボーン連動の値は、カードの **連動の設定** にあります。
- エディタの道具で作る Shot パーティクルは、**Collides With** からレイヤー 2(Ignore Raycast)と 13(手の球)を外した状態になります。サンプルシーンでは、設定を射出口ごとの新しい欄に移し、Shot パーティクルからも同じレイヤーを外しました。プレハブの Shot パーティクルでは、レイヤー 2(Ignore Raycast)だけを外してあります。

### Removed / 削除

- `shotSpeed`, `maxRange`, `castRadius`. Move them to `shotSpeeds`, `maxRanges`, `castRadii` on each card.
- `hitMask`. Move it to **Collision > Collides With** on each emitter's particle system.
- `streamRate`, `streamJoin`, `streamHitMode`, `streamHitInterval`. Move them to `streamRates`, `streamJoins`, `streamHitModes`, `streamHitIntervals` on each card.
- `fireClips`, `fireVolumes`. Move them to the AudioClip and Volume of the AudioSource in `fireSources`.
- `impactClips`, `impactVolumes`. Move them to the AudioClip and Volume of the AudioSource in `impactSources`.
- `fireVoices`, `impactVoices`. Move one source per emitter to `fireSources`, `impactSources`.
- `pitchJitter`. No replacement; the pitch is the AudioSource's Pitch and no longer varies.
- `soundOnPlayers`, `soundOnWorld`, `soundOnMoving`. No replacement; sounds and impact particles play on every hit.
- `soundCullDistance`. Move it to the Far of the `VRC_SpatialAudioSource` on each source.
- `fireMinInterval`, `impactMinInterval` (old defaults 0.05 / 0.08). Move them to `fireMinIntervals`, `impactMinIntervals` on each card.
- `boneStrength`, `boneYawMax`, `bonePitchUpMax`, `bonePitchDownMax`, `boneSmooth`, `boneMinSpeed`, `boneMaxSpeed`. Move them to `boneStrengths`, `boneYawMaxes`, `bonePitchUpMaxes`, `bonePitchDownMaxes`, `boneSmooths`, `boneMinSpeeds`, `boneMaxSpeeds` on each card.
- JSON export and import of number fields (the inspector's **JSON (values)** section, **Values JSON** in the right-click menu, and `GunnerValueSchemas.Register`).
- `shotSpeed`、`maxRange`、`castRadius`。各カードの `shotSpeeds`、`maxRanges`、`castRadii` へ移してください。
- `hitMask`。各射出口のパーティクルの **Collision > Collides With** へ移してください。
- `streamRate`、`streamJoin`、`streamHitMode`、`streamHitInterval`。各カードの `streamRates`、`streamJoins`、`streamHitModes`、`streamHitIntervals` へ移してください。
- `fireClips`、`fireVolumes`。`fireSources` に入れた AudioSource の AudioClip と Volume へ移してください。
- `impactClips`、`impactVolumes`。`impactSources` に入れた AudioSource の AudioClip と Volume へ移してください。
- `fireVoices`、`impactVoices`。射出口ごとに1つずつ、`fireSources`、`impactSources` へ移してください。
- `pitchJitter`。代わりはありません。音の高さは AudioSource の Pitch で決まり、毎回同じになります。
- `soundOnPlayers`、`soundOnWorld`、`soundOnMoving`。代わりはありません。どの着弾でも、音と着弾パーティクルが出ます。
- `soundCullDistance`。各音源の `VRC_SpatialAudioSource` の Far へ移してください。
- `fireMinInterval`、`impactMinInterval`(以前の既定値は 0.05 / 0.08)。各カードの `fireMinIntervals`、`impactMinIntervals` へ移してください。
- `boneStrength`、`boneYawMax`、`bonePitchUpMax`、`bonePitchDownMax`、`boneSmooth`、`boneMinSpeed`、`boneMaxSpeed`。各カードの `boneStrengths`、`boneYawMaxes`、`bonePitchUpMaxes`、`bonePitchDownMaxes`、`boneSmooths`、`boneMinSpeeds`、`boneMaxSpeeds` へ移してください。
- 数値の欄を JSON に書き出す機能と、JSON から読み込む機能(インスペクタの **JSON(数値)** の節、右クリックのメニューの **Values JSON**、`GunnerValueSchemas.Register`)を削除しました。

## [0.10.0] - 2026-11-19

Breaking: the fire and impact sounds, their volumes and the impact particles are now set per emitter. Values set in 0.9.0 for the six fields below are lost on update.

互換性のない変更です。発射音・着弾音・その音量・着弾のパーティクルを、射出口ごとに設定するようにしました。0.9.0 で下の6つの欄に入れた値は、更新すると消えます。

To update: before updating, note the six values on each rig. After updating, enter them again on each emitter's card. Leave a volume empty for 1. Up to 0.9.0, the impact particles were shared by all emitters. From this version onward, set them on every emitter's card; without them, hits from emitter 1 onward show no particles.

更新の手順: 更新の前に、各 rig の6つの欄の値を控えてください。更新した後に、射出口ごとのカードに入れ直してください。音量は、空のままなら 1 です。0.9.0 までは、着弾パーティクルを全部の射出口で共有していました。更新した後は、各射出口のカードにそれぞれ入れてください。入れていない場合、射出口 1 以降の着弾ではパーティクルが出ません。

### Changed / 変更

- `fireClips`, `impactClips`, `fireVolumes`, `impactVolumes`, `impactParticles` and `impactBursts` are arrays with the same index as `emitters`, shown on each emitter's card. A volume of 0 is silent; a missing volume is 1. A missing or 0 burst is 1. Removing an emitter removes its entries too. The inspector's **Sounds and particles** section is now **Sounds**.
- Value JSON (`GunnerValueBake`): the old keys `impactBurst`, `fireVolume` and `impactVolume` are skipped with a yellow "unknown key" and do not stop the import. The new arrays turn red when their length differs from the current length.
- The `GunnerRig` emitter card now shows its linked bones in a single list, parent to child, with the lead bone last. **+** adds the top bone's parent, **-** removes the selected bone. The "Add n parent bones" button has been removed.
- `fireClips`、`impactClips`、`fireVolumes`、`impactVolumes`、`impactParticles`、`impactBursts` は、`emitters` と同じ番号の配列になり、射出口ごとのカードに表示されます。音量は 0 なら無音、値が無ければ 1 です。パーティクルの数は、値が無いか 0 なら 1 です。射出口を外すと、その番号の値も外れます。インスペクタの **効果音とパーティクル** の節は **効果音** になりました。
- 数値の JSON(`GunnerValueBake`): 古いキーの `impactBurst`、`fireVolume`、`impactVolume` は、黄の「知らないキー」としてスキップされ、読み込みは中断されません。新しい配列の欄は、現在の長さと異なると赤になります。
- `GunnerRig` の射出口のカードで、連動ボーンを1つの一覧にまとめました。親から子の順に並び、最後の行が先頭の骨です。「+」でいちばん上の骨の親を足し、「-」で選んだ骨を外します。「親の骨を n 個足す」ボタンは削除しました。

### Removed / 削除

- `fireClip`. Move it to `fireClips`.
- `impactClip`. Move it to `impactClips`.
- `impactParticles` (one for the rig). Move it to `impactParticles` (one per emitter).
- `impactBurst`. Move it to `impactBursts`.
- `fireVolume`. Move it to `fireVolumes`.
- `impactVolume`. Move it to `impactVolumes`.
- `fireClip`。`fireClips` へ移してください。
- `impactClip`。`impactClips` へ移してください。
- `impactParticles`(rig に1つ)。`impactParticles`(射出口ごと)へ移してください。
- `impactBurst`。`impactBursts` へ移してください。
- `fireVolume`。`fireVolumes` へ移してください。
- `impactVolume`。`impactVolumes` へ移してください。

## [0.9.0] - 2026-11-18

### Added / 追加

- `GunnerRig.impactParticles` and `impactBurst`: particles burst at the hit point. They follow `soundOnPlayers` / `soundOnWorld` / `soundOnMoving`; `impactMinInterval` does not drop them.
- `GunnerRig.impactParticles` と `impactBurst`。当たった点で粒子を弾けさせます。`soundOnPlayers` / `soundOnWorld` / `soundOnMoving` に従い、`impactMinInterval` では間引きません。

### Removed / 削除

- `GunnerHitSplash` and the **Add Hit Splash** menu and button. Move its particle system to `impactParticles` and its `burst` to `impactBurst`.
- `GunnerHitSplash` と、メニューとボタンの **Add Hit Splash**。粒子は `impactParticles` へ、`burst` は `impactBurst` へ移してください。

## [0.8.0] - 2026-11-18

Removals and clean-up. Members nobody called, and fields that a Unity or VRChat feature already covers, are removed.

削除と整理です。呼ぶ者のいないメンバーと、Unity・VRChat の機能で足りる欄を消しました。

### Removed / 削除

- `GunnerSounds` (the component, its Udon program asset, its inspector and the **Add Gunner Sounds** menu and button), and the public Editor class `GunnerAudio` that lives in `GunnerSoundsEditor.cs` (`CreateVoice`, `ConfigureVoice`, `Rolloff`, `SetUpVoices`, `RigsOf`, `SoundsFor`). Use the rig's built-in sounds (`fireClip`, `impactClip` and the other sound fields), which stay.
- `streamWidth`, `streamWidthScales`, `streamTaper`. The rig no longer overwrites the stream particles' Trails > Width over Trail; set the width there on each particle system. A single shot's trail and a stream's line then have the same width; they cannot have separate widths. Rigs that used `streamWidth` get a different line width until the particles are set.
- `streamClearOnHit`. "Stop at first hit" always clears the emitter's flying particles on the first hit (the old default).
- `projectile`, `GunnerHitReceiver._OnOwnerHit` / `_OnOwnerCommit`, `_RetireHit`.
- `mounts`, `_SetMount`. Make the emitter a child of the Transform, or use a VRC Parent Constraint.
- `chainYawLimit`, `chainPitchUpLimit`, `chainPitchDownLimit`. The chain limit is always the per-bone limit times the number of bones (the old behaviour with the fields at 0).
- `_SetAimDirection` and the direction aim mode (`AimDirection`). Use `_SetAimTarget` or `_SetAimAngles`. The synced values of the other aim modes are unchanged.
- `_FireFrom` (use `_FireWith(emitter, 0)`), `_Unregister`, `_ForceStopStream`, `_IsCollisionOn`, `_LiveHitCount`, `_SlotUsed` / `_SlotKind` / `_SlotIndex` / `_SlotPayload` / `_SlotCount`, `_CastKind`, `_CastIndex`.
- `_SolveFor`, `_SolveWithin`, `_SolveFrom`, `_SolveNearest` and `solveDir`, `solveDistance`, `solveCasts`.
- `flightFlown`. `flightLength` and `flightSlot` are now private (`flightOn` stays public).
- `GunnerStream._Step` (the rig calls `_StepMasked`).
- `GunnerSounds`(コンポーネント、Udon のプログラムアセット、インスペクタ、メニューとボタンの **Add Gunner Sounds**)と、`GunnerSoundsEditor.cs` 内の Editor の公開クラス `GunnerAudio`(`CreateVoice`、`ConfigureVoice`、`Rolloff`、`SetUpVoices`、`RigsOf`、`SoundsFor`)。rig に内蔵の効果音(`fireClip`、`impactClip` ほか)は残ります。そちらを使ってください。
- `streamWidth`、`streamWidthScales`、`streamTaper`。rig は連射の粒子の Trails > Width over Trail を上書きしなくなりました。線の太さは各粒子の Trails > Width over Trail で決めます。単発の軌跡も連射の線も同じ幅になり、別々の幅は持てません。`streamWidth` を使っていた rig は、粒子側を直すまで線の太さが変わります。
- `streamClearOnHit`。「1回で止める」は、最初の当たりでいつもその射出口の飛んでいる粒子を消します(これまでの既定)。
- `projectile`、`GunnerHitReceiver._OnOwnerHit` / `_OnOwnerCommit`、`_RetireHit`。
- `mounts`、`_SetMount`。射出口をその Transform の子にするか、VRC Parent Constraint を使ってください。
- `chainYawLimit`、`chainPitchUpLimit`、`chainPitchDownLimit`。鎖の上限は、いつも「骨1本あたりの上限 × 骨の数」です(欄が 0 の時のこれまでの動き)。
- `_SetAimDirection` と向きでの狙い(`AimDirection`)。`_SetAimTarget` か `_SetAimAngles` を使ってください。ほかの狙いの同期する値は変わりません。
- `_FireFrom`(`_FireWith(emitter, 0)` を使う)、`_Unregister`、`_ForceStopStream`、`_IsCollisionOn`、`_LiveHitCount`、`_SlotUsed` / `_SlotKind` / `_SlotIndex` / `_SlotPayload` / `_SlotCount`、`_CastKind`、`_CastIndex`。
- `_SolveFor`、`_SolveWithin`、`_SolveFrom`、`_SolveNearest` と `solveDir`、`solveDistance`、`solveCasts`。
- `flightFlown`。`flightLength` と `flightSlot` は private になりました(`flightOn` は公開のまま)。
- `GunnerStream._Step`(rig は `_StepMasked` を呼びます)。

## [0.7.0] - released in 0.8.0 / 0.8.0 に含めて公開

### Added / 追加

- `GunnerRig.fireAnimator`: an optional Animator that plays a pre-fire animation. Single shots from `_FireWith(emitter, payload)` then wait: the rig sets the bool `GunnerPre<e>` (e = emitter index) and shoots when an Animation Event calls `_AnimFire` (SendCustomEvent). It gives up after 3 seconds, and when the owner changes, without shooting and clears the bool. Only one shot waits at a time; volleys and streams do not wait. New public methods: `_AnimFire`, `_IsPreFiring`.
- `GunnerAutoAim.firePayloads`: the integer passed to `_FireWith` for each emitter (empty or short = 0). It does nothing while `_IsPreFiring()` is true.
- `GunnerRig.fireAnimator`: 撃つ前のアニメを流す Animator(任意)です。入れると `_FireWith(emitter, payload)` の単発は、すぐには撃たず、bool `GunnerPre<e>`(e = 射出口の番号)を真にして待ち、Animation Event が `_AnimFire`(SendCustomEvent)を呼んだ時に撃ちます。3 秒待っても合図が来ない時と、持ち主が替わった時は、撃たずにやめて bool を戻します。待つのは 1 度に 1 つで、一斉射と連射は待ちません。公開メソッドが増えました: `_AnimFire`、`_IsPreFiring`。
- `GunnerAutoAim.firePayloads`: 射出口ごとに `_FireWith` へ渡す整数です(空・短い所は 0)。`_IsPreFiring()` が真の間は何もしません。

### Changed / 変更

- Nothing existing changes. With `fireAnimator` empty, behaviour is the same as 0.6.0.
- 既存の動きは変わりません。`fireAnimator` が空なら 0.6.0 と同じ動きです。

## [0.6.0] - released in 0.8.0 / 0.8.0 に含めて公開

### Added / 追加

- `GunnerAutoAim`: a new component that makes a rig aim at and shoot players inside a trigger `BoxCollider`. Put it on the same GameObject as the collider (Is Trigger on), not on the rig's GameObject. Every device keeps the list of players in the zone; only the rig's owner picks the target (the player nearest to the zone centre), picks the emitter nearest to the aim point, aims and fires (`_SetAimEmitters` → `_SetAimTarget` → `_FireWith`). Fields: `rig`, `zone`, `interval` (0.2), `fireInterval` (3), `aimHeight` (0.7), `switchWait` (0.5), `recheckInterval` (1). It has no sync, no network events and no public methods.
- Built-in sounds on `GunnerRig`: `fireClip`, `impactClip`, `fireVolume`, `impactVolume`, `pitchJitter`, `fireVoices`, `impactVoices`, `fireMinInterval`, `impactMinInterval`, `soundOnPlayers`, `soundOnWorld`, `soundOnMoving`, `soundCullDistance`. They play the fire sound at the emitter and the impact sound at the hit point, like `GunnerSounds`. The repeated fire sound during a stream is not included.
- `GunnerAutoAim`: トリガーの `BoxCollider` の中にいる人を、rig に狙わせて撃たせる新しいコンポーネントです。コライダーと同じ GameObject(Is Trigger 入)に付け、rig の GameObject には付けません。範囲内の一覧はどの端末も持ち、狙う相手(範囲の中心に一番近い人)と射出口(狙う点に一番近いもの)を選んで向けて撃つのは rig の持ち主だけです(`_SetAimEmitters` → `_SetAimTarget` → `_FireWith`)。欄: `rig`、`zone`、`interval`(0.2)、`fireInterval`(3)、`aimHeight`(0.7)、`switchWait`(0.5)、`recheckInterval`(1)。同期、ネットワークイベント、公開メソッドは持ちません。
- `GunnerRig` に効果音を内蔵しました: `fireClip`、`impactClip`、`fireVolume`、`impactVolume`、`pitchJitter`、`fireVoices`、`impactVoices`、`fireMinInterval`、`impactMinInterval`、`soundOnPlayers`、`soundOnWorld`、`soundOnMoving`、`soundCullDistance`。`GunnerSounds` と同じく、発射音は射出口で、着弾音は当たった点で鳴ります。連射中の発射音の繰り返しは入っていません。

### Changed / 変更

- Nothing existing changes. With the clips empty, a rig makes no sound, as before. `GunnerSounds` is unchanged; if both the rig and a `GunnerSounds` have clips, the sound plays twice.
- 既存の動きは変わりません。クリップが空なら、これまでどおり rig は音を鳴らしません。`GunnerSounds` は変えていません。rig と `GunnerSounds` の両方にクリップを入れると、音が 2 重に鳴ります。

## [0.5.0] - 2026-11-17

First public release. Versions before 0.5.0 were not published.

最初の公開版です。0.5.0 より前の版は公開していません。

### Added / 追加

- `streamWidthScales`: per-emitter multiplier on the stream line width (`streamWidth`). Empty or 0 means 1x, the same as before.
- `streamClearOnHit`: with "Stop at first hit", choose whether the first hit clears that emitter's flying particles and trails. The default is `true`, the same as before; `false` keeps the running line unbroken. It is read at every hit.
- `streamWidthScales`: 連射の線の幅(`streamWidth`)に、射出口ごとに掛ける倍率です。空か 0 なら 1 倍で、これまでと同じです。
- `streamClearOnHit`: 「最初の着弾で止まる」連射で、最初に当たったときにその射出口の飛んでいる粒と軌跡を消すかを選べます。既定は `true` でこれまでと同じです。`false` にすると、続いている線が途切れません。着弾のたびに読み直します。

### Changed / 変更

- The minimum VRChat Worlds SDK is now 3.10.0 (`com.vrchat.worlds >=3.10.0`).
- 必要な VRChat Worlds SDK を 3.10.0 以上にしました(`com.vrchat.worlds >=3.10.0`)。

## [0.4.0] - unreleased / 非公開

### Added / 追加

- Extra linked bones: `linkExtraBones` / `linkExtraEmitter` add parent bones to a link. The aim angle is split evenly, so every bone turns by the same amount. `chainYawLimit` / `chainPitchUpLimit` / `chainPitchDownLimit` cap the whole chain.
- Per-emitter aim limit: `aimMaxAngles`.
- Emitter sets: `_SetAimEmitters(mask)` chooses which emitters aim, stream and volley. `GunnerHandController.useEmitters` sets it while the ball is held.
- `_FireVolley(payload, mask, offsets)`: a volley with an emitter bit mask and per-emitter angle offsets.
- `firePayload` in `_OnFire`.
- `_SolveWithin`, `_SolveFrom`, `_SolveNearest` and `solveCasts`.
- Smooth follow: `boneMaxSpeed` limits how fast the linked bones turn.
- JSON export and import of number fields (the `GunnerRig` inspector and the component's right-click menu).
- 追加の骨の連動: `linkExtraBones` / `linkExtraEmitter` で、連動に親の骨を足せます。狙いの角度を等分するので、どの骨も同じだけ回ります。`chainYawLimit` / `chainPitchUpLimit` / `chainPitchDownLimit` で、つながり全体の角度に上限を付けられます。
- 射出口ごとの角度の上限: `aimMaxAngles`。
- 狙いの射出口の組: `_SetAimEmitters(mask)` で、狙い・連射・一斉射撃に使う射出口を選べます。`GunnerHandController.useEmitters` は、球を持っている間この組を使います。
- `_FireVolley(payload, mask, offsets)`: 使う射出口(ビットの組)と、射出口ごとの角度のずれを指定する一斉射撃です。
- `_OnFire` で `firePayload` を読めます。
- `_SolveWithin`、`_SolveFrom`、`_SolveNearest` と `solveCasts`。
- なめらかな追従: `boneMaxSpeed` で、連動する骨の回る速さに上限を付けられます。
- 数値の欄を JSON に書き出し、読み込めます(`GunnerRig` のインスペクタと、コンポーネントの右クリックのメニュー)。

## [0.3.0] - unreleased / 非公開

### Added / 追加

- `GunnerRig._CastKind()` and `GunnerRig._CastIndex()`: read what the last line-of-fire check hit (kind and index), so a shooter can skip a shot that would hit the wrong target.
- `GunnerRig._CastKind()` と `GunnerRig._CastIndex()`: 直前の射線の判定が何に当たったか(種類と番号)を読み取れます。撃つ前に、狙っていない相手に当たる射撃を取りやめるのに使えます。

### Changed / 変更

- Code comments are now in Japanese. Identifiers and the API are unchanged.
- コードのコメントを日本語にしました。識別子と API は変わりません。

## [0.2.0] - unreleased / 非公開

### Added / 追加

- `GunnerHitReceiver._OnFire`: called when a shot or stream is fired.
- `GunnerSounds`: plays fire and impact sounds from the `_OnFire` and hit notifications (the package ships no audio clips; assign your own).
- `GunnerHitReceiver._OnFire`: 単発と連射を撃ったときに呼ばれます。
- `GunnerSounds`: `_OnFire` と着弾の知らせで、発射音と着弾音を鳴らします(音声ファイルは同梱しません。各自で割り当ててください)。

## [0.1.0] - unreleased / 非公開

### Added / 追加

- `GunnerRig`: emitters, aiming, single shots, synced hit records, and receiver registration.
- `GunnerStream`: streams that stop at the first hit, or keep hitting.
- `GunnerHitReceiver`, `GunnerHitSplash`, and the hand controller (`GunnerHandController` and its parts).
- Editor: setup menu (`GameObject/Gunner/`), inspectors, check window, Japanese and English UI.
- `GunnerRig`: 射出口、狙い、単発、着弾の記録の同期、受け手の登録。
- `GunnerStream`: 最初の着弾で止まる連射と、当たり続ける連射。
- `GunnerHitReceiver`、`GunnerHitSplash`、持って撃つ球(`GunnerHandController` と部品)。
- エディタ: 設置メニュー(`GameObject/Gunner/`)、インスペクタ、点検の窓、日本語と英語の UI。
