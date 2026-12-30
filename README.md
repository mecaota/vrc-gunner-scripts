# Gunner

> [!NOTE]
> 開発は複数パッケージをまとめたモノレポ [vrc-scripts](https://github.com/mecaota/vrc-scripts) へ移行中です。1.0.0 になるまでは、このリポジトリと vrc-scripts の両方を更新します。VCC / ALCOM に登録済みの URL は、そのまま使えます。

VRChat ワールド(UdonSharp)向けの汎用プロジェクタイル発射ライブラリです。

- 射出口(`GunnerEmitter`)、照準、単発射撃、連射を提供します
- ヒット情報(ワールド・動くオブジェクト・プレイヤー)を同期し、レシーバー(`GunnerHitReceiver`)へ通知します
- 発射音・着弾音・着弾パーティクルを `GunnerController` に内蔵しています。検知エリア(`BoxCollider`)内のプレイヤーを自動で狙って撃つ `GunnerAutoAim` も同梱しています

開発の初期段階です(0.20.0)。API は今後変更される可能性があります。

Unity 6000.0.67f1 と VRChat Worlds SDK 3.10.0 以上が必要です。UdonSharp は SDK に同梱されています。

## インストール

### VCC(VRChat Creator Companion) / ALCOM から

1. [配布ページ](https://github.pito.run/vrc-gunner-scripts/)を開き、上部の「Add to VCC」を押してリポジトリを追加します。
   - ボタンが反応しない場合は、VCC の `Settings` → `Packages` → `Add Repository` に `https://github.pito.run/vrc-gunner-scripts/index.json` を貼り付けます。
2. ワールドのプロジェクトを「Manage Project」で開き、「Gunner」を追加します。

### 手動インストール

[Releases](https://github.com/mecaota/vrc-gunner-scripts/releases) から `com.mecaota.gunner-x.y.z.zip` をダウンロードし、Unity プロジェクトの `Packages/com.mecaota.gunner/` に展開してください。`.unitypackage` 版も用意しています。

## 撃つしくみ

1. **射出口(`GunnerEmitter`)** — 射出口ごとの設定を持つコンポーネントです。`turns`(Inspector 表示: Target Rotation Transform)の 1 行目が発射位置と照準の Transform になり、弾はその +Z 方向へ飛びます。照準されていないときは、この初期向きが基準になります。1 行目には射出口自身の Transform を入れるのが標準ですが、別の Transform を割り当てることもできます。`GunnerController` の `muzzles` の並び順が射出口番号(0〜15)になり、1 つの rig に最大 16 個(`GunnerController.MaxEmitters`)まで登録できます。`shotParticle` には弾用の `ParticleSystem`(Simulation Space は World)を設定できます。同じ位置から単発弾と連射ビームなど 2 種類の弾を撃つ場合は、別々の GameObject に `GunnerEmitter` を 1 つずつ配置してください。同じ Transform を 2 つの射出口の 1 行目に入れると、毎フレーム互いの照準を上書きし合います。
2. **rig(`GunnerController`)** — 照準、当たり判定、ヒット情報の同期、レシーバー管理を担当する本体コンポーネントです。同期方式が `Manual` のため `VRC Object Sync` と同じ GameObject には置けません。併用する場合は、`VRC Object Sync` を持つ GameObject の子などに配置してください。発射など同期を伴う操作を呼ぶと、そのプレイヤーの端末が rig のオーナー権を取得します。
3. **単発(`Single`)** — `Fire()` は、照準対象の射出口(`aimEmitters`、既定はすべて)のうち `fireMode` が `Single` の射出口を一斉に撃ちます。`_FireWith(emitter, payload)` は `emitter >= 0` を指定すると、`fireMode` や `aimEmitters` に関係なくその射出口から整数 `payload` 付きで単発を発射します(`emitter < 0` は `Single` 射出口の一斉発射です)。`_FireVolley(payload, mask, offsets)` は `mask` と現在の `aimEmitters` の両方に含まれる射出口だけを選び、射出口ごとの角度オフセット(`offsets`)を加えて発射します。命中する弾は `shotSpeed` の速さで飛び、着弾時刻にレシーバーへ通知されます。
   - **着弾時の再判定(`recheckOnImpact`)** — 既定でオンです。プレイヤーに当たった単発(`!hitStream`)が着弾時刻に達した瞬間、撃たれた本人の端末で、そのプレイヤーの体がまだヒット位置にあるかを再判定します。判定対象は、本人の端末がヒット同期を受信して `Launch(s)` で解決したワールド座標(`launchWorld[s]`)で、判定半径は `bodyRadius + castRadius + recheckSlack` です。`recheckSlack` の既定値 0.1 m は、静止中にかすめた弾が外れ扱いになるのを防ぐ余裕です。範囲外に出ていれば、その端末ではヒットを破棄し、`_OnHit` / `_OnHitGone` の呼び出し、着弾音・パーティクル再生、`hitLive` への反映を行いません。再判定できるのは、本人の端末がヒット同期を受信してから着弾時刻までの移動だけです。受信前のネットワーク遅延中に避けたりテレポート・リスポーンしたりした場合は、従来どおりヒットします。近距離や高速な弾はほとんど破棄されません。オフにすると、発射時の判定のみで全員のヒットを確定します。
4. **連射(`Stream`)** — 継続中はパーティクルを出し続けます。`StartStream()` / `_StartStreamWith(payload)` で、照準対象(`aimEmitters`)のうち `fireMode` が `Stream` の射出口の連射を開始し、`StopStream()` で停止します。対象に `Stream` 射出口がなければ `StartStream()` は何もしません。`StopStream()` が止めるのは、その端末で開始した連射だけです。連射の当たり判定は ParticleSystem の Collision コールバックを使いません。代わりに `StreamCollide()` が各パーティクル経路に対し、`SphereCastNonAlloc`(`collidesWith` レイヤー対象)とプレイヤーカプセル判定を実行します。そのため Collision モジュールがオフでも当たり判定は有効です。ただし `shotParticle` が未設定の射出口は連射を出せません。何かに触れている間は `streamHitInterval` ごとにヒットを記録します。`preFireClip` がある場合の開始タイミングは「撃つ前のアニメーション」を参照してください。
5. **トリガー用の補助メソッド** — `TriggerDown()` は `StartStream()` を呼んでから `Fire()` を呼びます。`TriggerUp()` は `StopStream()` を呼びます。射出口の `fireMode` に応じて、連射と単発の一斉発射をまとめて制御できます。
6. **ヒット履歴の同期(`SyncSlots = 16`)** — ヒットは 1 件ずつ記録され、rig が同期リングバッファ(`SyncSlots = 16`)で全端末へ同期します。`maxHits`(1〜16)はその端末が保持する履歴数を絞るだけで、Android 端末で減らしても PC 端末と同期ずれを起こしません。レシーバーは現在のヒット情報を rig の `hit*` フィールドから読み取ります。
   - `hitSlot` / `hitSeq`: スロット番号と通算シーケンス番号
   - `hitEmitter`: 発射した射出口番号
   - `hitKind` / `hitIndex` / `hitBone`: ヒット種別(`KindWorld` / `KindMoving` / `KindPlayer`)、`movers` インデックスまたは `playerId`、`HumanBodyBones` の int(-1 = プレイヤー根元)
   - `hitLocal` / `hitPoint` / `hitDistance`: ローカル座標、ワールド座標、射出口からの距離
   - `hitPayload` / `hitStream`: `payload` 値、連射のヒットかどうか
   - `hitReplay`: Late Joiner 向けに復元した履歴なら `true`。演出や音は再生しないでください
   - `hitResolved`: ターゲットが現在も存在して座標を解決できたか

### レシーバー(`GunnerHitReceiver`)

`GunnerHitReceiver` を継承して必要なメソッドだけを override し、rig の `receivers` に追加します。実行中に `rig._Register(this)` で追加することもできます。

| コールバック | 呼ばれる端末 | 呼ばれるタイミングと参照するフィールド |
|---|---|---|
| `_OnFire(rig)` | 全端末 | 単発が発射されたとき、または連射が始まったとき。`fireEmitter`(-1 = 連射開始)、`fireStream`、`fireReplay`、`firePayload` を読みます。 |
| `_OnHit(rig)` | 全端末 | ヒットが到達したとき。`hit*` フィールドを読みます。 |
| `_OnHitGone(rig)` | 全端末 | 到達済みのヒットが破棄・削除・上書きされたとき。 |
| `_OnGunnerLateStep(rig)` | 全端末 | `wantsLateStep` が `true` のときのみ毎フレーム。スロットごとの配列 `hitStart`、`hitWorld`、`hitLive` が更新されます。`wantsLateStep` は初期化時と `_Register` 時のみ参照されるため、実行中に切り替えた場合は `rig._RefreshReceivers()` を呼んでください。 |
| `_OnGunnerOwner(rig)` | 全端末 | rig のオーナーが変わったとき。 |

rig 自身は `payload` の値を解釈しません。意味付けはレシーバー側で決めてください。

ほかに利用できる公開メソッド: `StopFire()`(飛翔中の未到達弾を破棄し、到達済みのヒットは残す)、`ClearHits()`(すべてのヒット履歴を削除)、`_SetAimTarget(worldPoint)` / `ResetAim()`、`_SetAimEmitters(mask)`、`BoneFollowOn()` / `BoneFollowOff()`、`_SetCollision(on)`。

### 手持ちの発射器(`GunnerHandController`)

VR やデスクトップでオブジェクトを手に取り、トリガーで rig を撃つためのコンポーネントです。`GunnerPickupInput` と組にして使います。

- **照準点** — `GunnerPickupInput` の Transform 正面方向へ、対象射出口の `maxRange`(1 m 以上)だけ離れた点を狙います。`emitter = -1` のときは射出口 0 の `maxRange` を参照します。
- **`emitter = -1` のとき** — `useEmitters`(0 なら既存マスクを維持。初期状態では全射出口)に含まれる射出口をまとめて制御します。このコンポーネントがマスクを設定した場合(`useEmitters != 0` または `emitter >= 0`)のみ、所持終了時に全射出口(`-1`)へ戻します。`Single` の射出口は `_FireWith(-1, payload)` で即座に一斉発射し、`Stream` の射出口は `_StartStreamWith(payload)` で連射を開始します。`Stream` 側に `preFireClip` がある場合は `_AnimFire` を待ちます。
- **`emitter >= 0` のとき** — `useEmitters` を無視し、その番号の射出口だけを狙って撃ちます。`Single` は `_FireWith(emitter, payload)`、`Stream` は `_StartStreamWith(payload)` を呼び、どちらも `preFireClip` があれば `_AnimFire` を待ちます。
- **連射の当たりタイミング(`collideMode`)** — `Always` は常時当たりを記録します。`After release` はトリガーを放してから `releaseWindow` 秒以内、かつ飛翔中パーティクルが残っている間だけ `streamHitInterval` ごとに当たります。`followBone` をオンにすると所持中だけボーン連動を有効にし、オーナー権を先に取得します。

### 主なフィールドと既定値

`GunnerController`(rig)のフィールド:

| フィールド | 既定値 | 説明 |
|---|---|---|
| `muzzles`(射出口 / Emitters) | 空 | `GunnerEmitter` の一覧。並び順が射出口番号(0〜15)になります(`GunnerPre<n>`、`useEmitters`、`emitterSwitches` が参照)。 |
| `receivers`(受け手 / Receivers) | 空 | ヒット通知を送る `GunnerHitReceiver` の一覧。実行中は `_Register` で追加できます。 |
| `movers`(動く物 / Moving objects) | 空 | 動くオブジェクトの Transform。これ(またはその子)へのヒットは、そのオブジェクトに追従します。 |
| `fireAnimator`(撃つ前のアニメ / Pre-fire animator) | 空 | 撃つ前のアニメーションを再生する Animator(「撃つ前のアニメーション」を参照)。空なら即座に撃ちます。 |
| `maxHits`(記録数 / Hit records) | 16 | この端末で保持するヒット履歴の数(1〜16)。 |
| `playerRadius`(体の太さ / Body radius) | 0.12 | プレイヤーの体の半径。ターゲットの目の高さに対する割合です(0.08〜0.5 m にクランプ)。 |
| `recheckOnImpact`(ぶつかった瞬間に確かめる / Recheck on impact) | オン | 撃たれた本人の端末で、単発の着弾時に体との交差を再判定します(詳細は「撃つしくみ」の単発を参照)。 |
| `recheckSlack`(確かめ直しの余裕 / Recheck slack) | 0.1 | `recheckOnImpact` の判定半径に加える余裕(m)。 |
| `boneFollow`(最初から連動する / Linked at start) | オフ | 開始時にボーン連動を有効にするかの初期状態。実行中は `BoneFollowOn()` / `BoneFollowOff()` で切り替えます。 |

`GunnerEmitter` ごとのフィールド:

| フィールド | 既定値 | 説明 |
|---|---|---|
| `turns`(Target Rotation Transform) | 行なし | 1 行目: 発射位置・照準 Transform(+Z = 初期向き)。2 行目以降: 連動するボーン(先端 → 根元)。 |
| `turnLimits`(可動域 / Limit) | 行なし(追加行の初期値は 60) | 行ごとの可動域(度)。1 行目: 初期向きからの角度。ボーン行: ボーン 1 本あたりの角度。0 = 回さない。 |
| `fireMode`(撃ち方 / Fire mode) | Single | `Single` または `Stream`。`TriggerDown()` と `GunnerHandController` での撃ち方を決めます。 |
| `shotSpeed`(弾の速さ / Shot speed) | 25 | 弾速(m/秒)。 |
| `maxRange`(射程 / Range) | 30 | 最大射程(m)。 |
| `castRadius`(弾の半径 / Shot radius) | 0.05 | 当たり判定の半径(m)。 |
| `preFireClip` / `postFireClip` | 空 | 射出口を指定した `_FireWith(emitter, payload)` や連射開始の前後に再生するクリップ(「撃つ前のアニメーション」を参照)。 |
| `streamRate`(連射の量 / Stream rate) | 12 | 連射で 1 秒あたりに出すパーティクル数。 |
| `streamHitInterval`(当たりの間隔 / Hit interval) | 0.25 | 連射のヒットを記録する最短間隔(秒)。 |
| `streamCollide`(連射の当たり判定 / Stream collision) | オン | 連射の当たり判定を有効にするか。実行中に `_SetCollision(false)` を呼ぶと全射出口でオフになります。 |
| `boneStrength`(連動の割合 / Link share) | 1 | 照準角度のうちボーンが受け持つ割合(0〜1)。 |
| `boneSmooth` / `boneMinSpeed` / `boneMaxSpeed` | 10 / 30 / 0 | ボーン追従の速度設定。`boneMaxSpeed` が 0 なら上限なし。 |

弾が当たるワールドのレイヤーは、射出口の `shotParticle` の **Collision > Collides With** で決まります。Collision モジュールがオフでもこのマスクを参照します。プレイヤーのレイヤー(9、10)はマスクから除外され、プレイヤーにはレイヤー設定に関係なくオーナー自身も含めて当たります。見た目のパーティクルは、Collision モジュールがオンならプレイヤーの体でも止まります。`shotParticle` が未設定の射出口は、単発ではプレイヤーのみに当たり、連射は発射されません。

rig は起動時(`Init()`)に各射出口の設定を内部配列へコピーします。Unity エディターの Play モード中に `GunnerEmitter` のインスペクターを変更すると `GunnerController._LoadMuzzles()` が呼ばれ、`shotSpeed`、`maxRange`、`streamRate`、音量/クリップ、可動域 `turnLimits` などは即座に反映されます。ただし、以下の項目は起動時の状態から変わりません。

- 射出口の数、`fireMode`、`streamCollide`(実行中の切り替えは `_SetCollision(on)` を使用)
- `turns` のボーン構造や初期姿勢(`InitAimFrames()` で 1 回だけ構築)
- 連射の経路リングバッファ容量 `cap`(起動時の `maxRange / shotSpeed * streamRate` から算出するため、実行中に増やしても容量は拡大しません)
- `shotParticle` の初期 Collision モジュール有効状態(`baseCollision`)
- `GunnerController` 側の `maxHits`(起動時固定)や、`GunnerHitReceiver.wantsLateStep` の変更(変更時は `_RefreshReceivers()` が必要)

連射を 1 本の線につなぐには、射出口の `shotParticle` で Trails をオンにし、**Trails > Mode** を `Ribbon` にします。Trails がオフのときや Mode が `Particles` のときはつながりません。線の太さは **Trails > Width over Trail** で決まり、連射を止めてすぐ再開すると直前の最後尾パーティクルとつながります。単発と連射で同じパーティクルシステムを共有すると、Mode が `Ribbon` の間は単発の軌跡が出ません。連射する射出口どうしで共有すると Ribbon が射出口をまたいでつながります。射出口ごとに専用のパーティクルシステムを用意してください。

### ボーン連動

- **ボーンへの追従** — 射出口の GameObject に `VRC Position Constraint` を追加し、Source にボーンを指定します。位置だけをボーンに追従させて回転は照準に任せることで、射出口自身を `turns` の 1 行目にしたまま運用できます。`turns` に登録した Transform には `VRC Parent Constraint` を使わないでください。照準の回転を上書きしてしまいます。
- **初期向き** — 初期向きは射出口の親と一緒に回転しますが、アニメーションでのみ動くボーンには追従しません。アニメーションで動くボーンに初期向きを合わせるには、そのボーンを `turns` の 2 行目以降に加えるか、ボーンの子に空の GameObject を置いて 1 行目に指定します。この場合コンストレイントは不要です。
- **連動するボーン** — `turns` の 2 行目以降は照準に合わせて回転します。2 行目が先端のボーン、3 行目以降はその祖先ボーンである必要があります。照準角度はボーン数で均等に割り振られ、各行の `turnLimits` まで回転します。ボーンが動くのはボーン連動がオンの間(`boneFollow` / `BoneFollowOn()`)のみです。`boneStrength` と追従速度は射出口ごとに設定します。

`turns` とボーン設定は射出口ごとに独立していますが、複数の射出口が同じ先端ボーンを共有している場合、ボーンは一度に 1 つの射出口にだけ従います。従うのは、ボーンが動き始めた時点で照準対象(`aimEmitters`)に含まれている射出口のうち番号が最も小さいものです。ボーンが初期姿勢に戻るまでその射出口が制御を続け、その間は同じボーンを共有するほかの射出口も同じ向きを向きます。

### 内蔵の音と着弾のパーティクル

`GunnerController` だけで、発射音・着弾音の再生と着弾点でのパーティクル放出を行えます。設定は `GunnerEmitter` ごとに持ち、全端末が発射・ヒットイベントからローカルで再生するため、同期データは増えません。

| フィールド | 既定値 | 説明 |
|---|---|---|
| `fireSource` / `impactSource` | 空 | 再生する `AudioSource`。音量・ピッチ・減衰距離は `AudioSource` 側で設定します。空なら鳴らしません。 |
| `fireClip` / `impactClip` | 空 | 再生前に `AudioSource` へ設定するクリップ。空なら `AudioSource` にもともと入っているクリップを鳴らします。共有時は最後に入れられたクリップになります。 |
| `fireMinInterval` / `impactMinInterval` | 0 | 再生位置(`AudioSource.time`)がこの秒数未満の間は、次の音をスキップします。再生終了後は即再生し、0 なら毎回頭から鳴らし直します。例: `impactMinInterval` を 0.08 にすると連射の着弾音がうるさくなりすぎません。 |
| `impactParticle` | 空 | 着弾点で放出する `ParticleSystem`。Simulation Space は World、+Z が飛び散る向きです。空なら出しません。 |
| `impactBurst` | 1 | 1 回の着弾で放出するパーティクル数(1 以上)。 |

- `fireSource` は配置した場所で鳴るため、射出口の近くに置いてください。連射開始時は、照準対象の `Stream` 射出口のうち `fireSource` を持つ最初の射出口のものを使います。連射中に発射音を繰り返すことはなく、開始時に 1 回だけ鳴ります。
- `impactSource` と `impactParticle` は着弾点へ移動されます。`impactSource` は rig の階層外に専用 GameObject として配置してください。rig や射出口と同じオブジェクトに置くと、着弾のたびに rig 本体が移動してしまいます。
- 1 つの `AudioSource` で同時に鳴る音は 1 つです。Late Joiner 向けに復元した履歴(`fireReplay`、`hitReplay`)や、ターゲットを解決できなかったヒット(`!hitResolved`)では、音とパーティクルを再生しません。
- Udon では実行中に `VRC_SpatialAudioSource` を追加できないため、Unity エディター上で `AudioSource` に追加しておいてください。

### 撃つ前のアニメーション

`GunnerController` に `fireAnimator` を指定し、各 `GunnerEmitter` に `preFireClip`(必要なら `postFireClip`)を設定したうえで rig の **Sync Animator** を実行します。`GunnerController` は `fireAnimator` と同じ GameObject に配置してください。別の場所にあると `_AnimFire` の Animation Event が届かず、弾が出ないままクリップだけが再生されます。

**単発の発射タイミング:**

- `_FireWith(emitter, payload)` で `emitter >= 0` を指定した場合、その射出口に `preFireClip` があればクリップを再生し、クリップ内の Animation Event(`SendCustomEvent` で `_AnimFire`)が呼ばれた瞬間に発射します。
- 発射後もクリップは末尾まで再生され、イベントより後ろの区間が初期姿勢へ戻るまでの待機時間になります。`GunnerAutoAim` もクリップ終了まで照準とボーンの向きを保ちます。
- いずれかの `preFireClip` が再生されている間は、`preFireClip` を持つ射出口への新しい `_FireWith` は無視されます。`postFireClip` の再生中に新しく撃つと `postFireClip` は途中で中断されるため、`postFireClip` は初期姿勢で終わるようにしてください。
- `preFireClip` が空の射出口や、`Fire()` / `_FireWith(-1, payload)` / `_FireVolley()` による一斉射撃は、クリップを待たずに即座に発射します。`TriggerDown()` の単発部分や、`GunnerHandController` の `emitter = -1` での単発も同様です。

**連射の開始タイミング:**

- `StartStream()` / `_StartStreamWith(payload)` では、照準対象(`aimEmitters`)の `Stream` 射出口のうち、`preFireClip` を持つ最初の射出口のクリップを待ち、`_AnimFire` で連射を開始します。他端末でもこのタイミングで連射が始まって見えます。
- 連射は `preFireClip` と `postFireClip` が終わったあとも継続します。`_AnimFire` より前に `StopStream()` を呼ぶと、連射の開始はキャンセルされます。再生中のクリップ自体は末尾まで流れます。
- ほかの `preFireClip` が再生中のときは、単発と同じルールに従います。`preFireClip` ありなら無視され、なしなら即座に開始します。

**アニメーション設定の注意点:**

- rig はクリップ長を実時間で待つため、Animator の再生速度は `1`、Update Mode は `Normal` にしてください。
- `_AnimFire` の Animation Event(`SendCustomEvent`)は、クリップの終わりより前に配置してください。イベントがない場合や届かない場合は、弾を発射せず、クリップが 2 回再生されることもあります。
- **Sync Animator** を押すと、`fireAnimator` 内の `Gunner_` レイヤーと `GunnerPre` パラメーターがすべて再生成されます。`preFireClip` を持つ射出口ごとに bool パラメーター `GunnerPre<n>`、クリップごとに Avatar Mask 付きのレイヤーが作られます。手動で変更しても次回押したときに上書きされるため、調整はクリップ側で行ってください。
- 自作のレイヤー・パラメーターは変更されません。`Gunner_` レイヤー群は元の先頭位置に再配置されるため、自作レイヤーとの前後関係を保つには `Gunner_` レイヤーをまとめて配置してください。
- 射出口の追加・削除・並べ替えやクリップ変更を行った場合は、**Sync Animator** を押し直してください。未同期の間は Check Window に警告が出ます。
- 体の同じ部位を動かす射出口には同じ `preFireClip` を設定し、1 つのレイヤーを共有させてください。別クリップにすると上位のレイヤーが優先されます。`preFireClip` を共有していても、`postFireClip` は射出口ごとに再生されます。
- `AnimatorOverrideController` には対応していません。

## 自動照準(`GunnerAutoAim`)

`GunnerAutoAim` は、足元が検知エリア(`BoxCollider`)内にあるプレイヤーを rig に狙わせて撃たせます。

設定手順:

1. 空の GameObject(例: `SenseZone`)を作成します。rig の子にしても構いませんが、rig 自身の GameObject には置かないでください。
2. `BoxCollider` と `GunnerAutoAim` を追加し、`BoxCollider` を無効化します。追加直後は有効かつトリガーではないため壁としてプレイヤーを止めてしまいますが、`GunnerAutoAim` は `Center` と `Size` のみを参照するため無効のままで動作します。
3. **検知エリアはプレイヤーの足元が入る高さに置き、底面が床より下まで届くようにしてください。** 判定は各プレイヤーの足位置(`GetPosition()`)のみを参照するため、床から浮いていたり底面が床と同じ高さだったりすると範囲外と判定されることがあります。
4. `rig` を設定します。`zone` を空のままにすると、同じ GameObject の `BoxCollider` を使います。
5. **`GunnerAutoAim` 専用の `GunnerController` を使用してください。** ほかのスクリプトや `GunnerHandController` が rig のオーナー権を取ると、その端末の `GunnerAutoAim` も自動で狙って撃ち始めます。

| フィールド | 既定値 | 説明 |
|---|---|---|
| `rig` | 空 | 制御対象の `GunnerController`。 |
| `zone` | 空 = 同じ GameObject の BoxCollider | 検知エリア。 |
| `interval` | 0.2 | ターゲット検索と照準の更新間隔(秒、下限 0.02 秒)。 |
| `fireInterval` | 3 | 発射間隔(秒)。`_FireWith` から次の `_FireWith` までを計測します。発射時刻の `interval` 1〜2 回分前から照準を始めます。`preFireClip` がこれより長い場合はクリップ終了まで待ちます。 |
| `aimHeight` | 0.7 | 狙う高さ。ターゲットの目の高さに対する割合です。 |
| `emitterSwitches` | 空 | 射出口ごとの有効/無効を示す GameObject の配列(射出口順)。非アクティブ(`!activeInHierarchy`)な射出口は使われません。空(null)または範囲外の射出口は常に有効です。 |
| `firePayloads` | 空 | 射出口ごとの `payload`(配列未設定・範囲外は 0)。射出口を並べ替えたり削除したりした場合は、この配列も合わせて更新してください。 |

動作のしくみ:

- 照準と発射を行うのは rig のオーナー端末だけです。`_FireWith` はオーナー権を取得するため、全端末で撃つとオーナー権を奪い合います。発射時刻の `interval` 1〜2 回分前から、検知エリア内で中心に最も近いプレイヤーを選びます。次に、有効な射出口(`emitterSwitches` 参照)からターゲットの照準点に最も近い射出口を選びます。壁や射程は判定しません。その上で `_SetAimEmitters(1 << emitter)` と `_SetAimTarget(point)` を呼び、`fireInterval` 経過後に `_FireWith(emitter, payload)` を呼びます。それ以外の時間帯やエリア内に誰もいない間は、`ResetAim()` と `_SetAimEmitters(-1)` を 1 回呼んで初期向きへ戻します。`preFireClip` 再生中は終了まで照準を保ちます。
- ローカル端末が新しく rig のオーナーになったとき、および無効化から復帰したときは、`fireInterval` だけ待機してから最初の弾を撃ちます。非オーナー端末はオーナー権を取らず、過去に自分が書き込んだ照準だけを `ResetAim()` と `_SetAimEmitters(-1)` で解除し、新しいオーナーの同期された照準を表示します。
- テレポート・リスポーン・着席中のプレイヤーも、その時点の足位置で判定します。rig のオーナー自身も検知エリア内にいればターゲットになります。
- スイッチで射出口を切り替えるには、`emitterSwitches` に空の GameObject を割り当てて、スイッチ用ギミック等でその有効/無効を切り替えます。射出口のグループごとにスイッチを分け、`GunnerAutoAim` は rig ごとに 1 つ配置してください。スイッチ用 GameObject や `GunnerAutoAim` の親オブジェクトが非アクティブになると `activeInHierarchy` が `false` になり、その射出口が無効化されるか自動照準が止まるため、親が常にアクティブな階層に置いてください。
- 照準が他端末へ同期されるのは、ボーン連動が有効(`boneFollow` オンかつ連動ボーンあり)の間、またはこの端末で連射している間だけです。ボーン連動がオフの単発では、他端末上では射出口が初期向きのまま見えますが、弾は同期された座標へ飛びます。

## はじめての使い方

1. 空の GameObject を作り、`GunnerController` を追加します。`VRC Object Sync` と同じ GameObject には置けないため、併用する場合は `VRC Object Sync` を持つ GameObject の子に置いてください。
2. 射出口ごとに rig の子の GameObject を作り、`GunnerEmitter` を追加します。Inspector の各チェック項目で **Fix**(直す)を押します。すると射出口自身が `turns` の 1 行目に入り、その下に `Shot` パーティクルが作成され、rig の **Emitters**(射出口)に登録されます。撃ちたい方向へ +Z 軸を向けてください。
3. 発射音・着弾音と着弾パーティクルを使う場合は、各 `GunnerEmitter` に `AudioSource` と `impactParticle` を設定します。独自の演出やダメージ処理には、`GunnerHitReceiver` を継承したスクリプトを作成して登録してください。
4. 自分のスクリプトから `TriggerDown()` / `TriggerUp()` などを呼びます。手持ち銃として使う場合は `GunnerHandController` と `GunnerPickupInput` を組み合わせます。
5. **Tools > Gunner > Check Window** を開き、表示されたチェック項目を解消します。

サンプルのプレハブ(`Prefab/GunnerController.prefab`、`Prefab/GunnerHandController.prefab`)とシーン(`Scene/Gunner.unity`)を同梱しています。

## エディターの機能

Inspector 上の一覧(Emitters / 射出口、Receivers / 受け手、Moving objects / 動く物、Target Rotation Transform)は、VRC Constraint の Sources と同様に操作できます。ドラッグで並べ替え、`+` で空行を追加、`-` で選択行を削除できます。複数オブジェクトの同時選択中は編集できません。

**Tools > Gunner > Check Window** は、開いているシーン内のすべての UdonSharp コンポーネントのチェック結果を一覧表示します。行をクリックすると対象オブジェクトを選択でき、**Fix** で自動修復できる項目もあります。同じチェック結果は各 Inspector 上部にも表示されます。

### 言語

Inspector と Check Window の下部にある **Language**(言語)ポップアップから、`Follow the editor`(エディタに合わせる)、`日本語`、`English` を選べます。選択内容は `EditorPrefs` に保存されます。

## ほかのパッケージから拡張する

次の 2 つはどちらも `Mecaota.Gunner.EditorTools` 名前空間にあります。`[InitializeOnLoad]` の静的コンストラクターから呼び出してください。

- `GunnerChecks.Register(IGunnerCheckProvider)`: 独自コンポーネントのチェック処理を追加します。結果は Inspector と Check Window に表示されます。
- `GunnerL10n.AddTable("Packages/<your.package>/Editor/strings.tsv")`: 独自のローカライズ表を追加します。タブ区切りで列は `key`、`ja`、`en` です。`<key>.tip` 行が `<key>` のツールチップになります。後から追加した表が先の表の同じキーを上書きします。

## 変更履歴

すべてのバージョンの変更履歴は [CHANGELOG.md](CHANGELOG.md) を参照してください。

## ライセンス

MIT([LICENSE](LICENSE) を参照)。
