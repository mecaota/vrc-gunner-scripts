# Gunner

VRChat ワールド（UdonSharp）向けの、弾を撃つための汎用ライブラリです。

- 射出口、狙い、単発、連射
- 当たりの記録（ワールド、動くオブジェクト、プレイヤー）を同期し、受け手に届けます
- 受け手は `GunnerHitReceiver` を継承し、必要なものだけを override します
- 発射音・着弾音と着弾のパーティクルを rig に内蔵しています。足が箱の中にあるプレイヤーを狙って撃つ `GunnerAutoAim` もあります

開発の初期段階です（0.20.0）。API は今後変わります。

Unity 6000.0.67f1 と、VRChat Worlds SDK 3.10.0 以上が必要です。UdonSharp は SDK に含まれています。

## インストール

### VCC（VRChat Creator Companion）/ ALCOM から

1. [配布ページ](https://github.pito.run/vrc-gunner-scripts/)を開き、上部の「Add to VCC」を押してリポジトリを追加します。
   - ボタンが反応しない場合は、VCC の `Settings` → `Packages` → `Add Repository` に `https://github.pito.run/vrc-gunner-scripts/index.json` を貼り付けます。
2. ワールドのプロジェクトを「Manage Project」で開き、「Gunner」を追加します。

### 手動インストール

[Releases](https://github.com/mecaota/vrc-gunner-scripts/releases) から `com.mecaota.gunner-x.y.z.zip` をダウンロードし、Unity プロジェクトの `Packages/com.mecaota.gunner/` に展開してください（`.unitypackage` 版もあります）。

## 撃つしくみ

1. **射出口** — 射出口は、設定を持つ `GunnerEmitter` コンポーネントです。Target Rotation Transform の一覧（`turns`）の 1 行目が狙いの Transform で、弾はそこから出て、その +Z 軸の向きへ飛びます（狙いで回されていないときは、この向きが初期の向きです）。1 行目には射出口自身の Transform を入れます。rig の `muzzles` の並び順が、射出口の番号になります。1 つの rig に置ける射出口は 16 個までです（`GunnerController.MaxEmitters`）。射出口ごとに、目に見える弾として `ParticleSystem` を `shotParticle` に入れられます（シミュレーション空間は World）。
2. **rig** — それ以外はすべて `GunnerController` が受け持ちます。狙い、当たり判定、同期する当たりの記録、受け手の一覧です。同期の方式が Manual なので、VRC Object Sync と同じ GameObject には置けません（rig を、VRC Object Sync のある GameObject の子に置いてください）。撃つと、その端末が rig のオーナー権を取ります。
3. **単発** — `Fire()` は、狙う射出口の組（既定ではすべて）のうち、撃ち方が Single（日本語の表示では「単発」。以下同じように括弧で添えます）の射出口から 1 回ずつ撃ちます。`_FireWith(emitter, payload)` は、撃ち方にかかわらず 1 つの射出口から、整数の payload を付けて単発を撃ちます。`_FireVolley(payload, mask, offsets)` は、ビットマスクで射出口を選び、射出口ごとに角度のずれを足して撃ちます。命中する弾は、射出口の `shotSpeed` の速さで飛びます。受け手が当たりを知るのは、弾が届いたときです。`recheckOnImpact`（既定でオン）のときは、プレイヤーに当たった弾が届いた瞬間に、撃たれた本人の端末で、体がまだそこにあるかを確かめ直します。見るのは、その端末が記録を受け取ったときに狙われていた点が、体の範囲（`recheckSlack` だけ広げる。既定は 0.1 m で、動いていないのに手足をかすめた弾が外れにならないようにするため）に入っているかです。入っていなければ、その端末では当たりになりません。`_OnHit` も `_OnHitGone` も呼ばれず、着弾音とパーティクルも出ず、`hitLive` にもなりません。確かめられるのは、本人の端末が弾を受け取ってから、弾が体に届くまでの間の動きだけです。それより前の通信の遅れの間に避けた、テレポートした、リスポーンした場合は、これまでどおり当たります。近距離の弾や速い弾は、ほとんど外れになりません。
4. **連射** — 連射は、続いている間パーティクルを出し続けます。`StartStream()` / `StopStream()`（または `_StartStreamWith(payload)`）で、狙う射出口の組のうち撃ち方が Stream（「連射」）の射出口の連射を始め、止めます。狙う射出口の組に Stream の射出口がなければ、`StartStream()` は何もしません。`StopStream()` が止めるのは、この端末で始めた連射だけです。連射は、パーティクルが何かに触れている間、`streamHitInterval` ごとに繰り返し当たります。撃つ前のクリップがある場合、連射は、射出口を指定した `_FireWith` の単発と同じく、クリップの合図で始まります（「撃つ前のアニメーション」を参照）。
5. **トリガー用の補助メソッド** — 射出口にはそれぞれ撃ち方（`fireMode`: Single か Stream）があります。`TriggerDown()` は `StartStream()` を呼んでから `Fire()` を呼びます。`TriggerUp()` は `StopStream()` を呼びます。
6. **当たりの記録** — 当たりは 1 つずつ記録になり、rig がそれを全員に同期します。同期する記録は常に 16 件です（`SyncSlots`、リングバッファ）。`maxHits`（1〜16）は、この端末が使う件数を絞るだけなので、Android で少なくしても PC と食い違いません。受け手は、今の当たりを rig の `hit*` の欄から読みます。`hitKind`（`KindWorld`、`KindMoving`、`KindPlayer`）、`hitIndex`（動くオブジェクトの番号か playerId）、`hitBone`、`hitPoint`、`hitLocal`、`hitEmitter`、`hitPayload`、`hitStream`、`hitReplay`（後から入室した人のために復元した記録。演出は飛ばしてください）、`hitResolved` です。

### 受け手

`GunnerHitReceiver` を継承して必要なものだけを override し、rig の `receivers` の一覧に加えます（実行中に `rig._Register(this)` を呼んでも構いません）。

| コールバック | 呼ばれる端末 | 呼ばれるとき |
|---|---|---|
| `_OnFire(rig)` | すべての端末 | 単発が射出口から出たとき、または連射が始まったとき。`fireEmitter`、`fireStream`、`fireReplay`、`firePayload` を読みます。 |
| `_OnHit(rig)` | すべての端末 | 当たりが届いたとき。`hit*` の欄を読みます。 |
| `_OnHitGone(rig)` | すべての端末 | 届いた当たりが、取り下げられたとき、消されたとき、上書きされたとき。 |
| `_OnGunnerLateStep(rig)` | すべての端末 | `wantsLateStep` がオンのときだけ、毎フレーム。このコールバックのために、`hitStart`、`hitWorld`、`hitLive` に値が入ります。rig が `wantsLateStep` を読むのは、初期化のときと `_Register` のときだけです。実行中に切り替えたら、`rig._RefreshReceivers()` を呼んでください。 |
| `_OnGunnerOwner(rig)` | すべての端末 | rig のオーナーが変わったとき。 |

rig 自身は payload を読みません。何を意味するかは受け手が決めます。

ほかに使える呼び出し: `StopFire()`（飛んでいる途中の弾を取り下げ、届いた当たりは残す）、`ClearHits()`（記録をすべて消す）、`_SetAimTarget` / `ResetAim`、`_SetAimEmitters(mask)`、`BoneFollowOn` / `BoneFollowOff`、`_SetCollision(on)`。

### 主な欄と既定値

rig の欄:

| 欄 | 既定値 | 意味 |
|---|---|---|
| `muzzles`（Emitters「射出口」） | 空 | `GunnerEmitter` を並べます。並び順が射出口の番号になります（`GunnerPre<n>`、`useEmitters`、`emitterSwitches` がこの番号を使います）。 |
| `receivers`（Receivers「受け手」） | 空 | 当たりを知らせる受け手（`GunnerHitReceiver`）。実行中は `_Register` で足せます。 |
| `movers`（Moving objects「動く物」） | 空 | 動くオブジェクト。これ（またはその子）への着弾は、そのオブジェクトに付いていきます。 |
| `fireAnimator` | 空 | 撃つ前のアニメーションを流す Animator（「撃つ前のアニメーション」を参照）。空ならすぐ撃ちます。 |
| `maxHits` | 16 | この端末が使う当たりの記録の数（1〜16）。 |
| `playerRadius` | 0.12 | 体の半径。プレイヤーの目の高さに対する割合です。 |
| `recheckOnImpact` | オン | 撃たれた本人の端末で、弾が体に届いたときに確かめ直します。弾を受け取ってから届くまでの間に体が外れていれば、その端末では当たりにしません（`_OnHit` も `_OnHitGone` も呼ばれず、`hitLive` にもなりません）。本人の端末に弾が届く前の通信の遅れの間の動きは確かめられないので、その間に避けた、テレポートした、リスポーンした場合は当たります。近距離の弾や速い弾は、ほとんど外れになりません。オフにすると、これまでどおり撃った瞬間だけで決めます。 |
| `recheckSlack` | 0.1 | `recheckOnImpact` の確かめ直しで、体の半径に足す余裕（m）。動いていないのに手足をかすめた弾が外れにならないようにします。 |
| `boneFollow` | オフ | 初期状態。開始時に、連動するボーンを狙いに合わせて回すかどうか。実行中は `BoneFollowOn` / `BoneFollowOff` で切り替えます。 |

`GunnerEmitter` ごとの欄:

| 欄 | 既定値 | 意味 |
|---|---|---|
| `turns`（Target Rotation Transform） | 行なし | 1 行目: 狙いの Transform（弾はここから出る。+Z = 初期の向き）。2 行目以降: 連動するボーン（先端 → 根元）。 |
| `turnLimits`（Target Rotation Transform の一覧の Limit「可動域」の列） | 行なし（新しく足した行の値は 60） | 行ごとの回せる角度の上限（度）。1 行目: 初期の向きからの角度。ボーンの行: ボーン 1 本あたりの角度。0 = 回さない。 |
| `fireMode` | Single | Single か Stream。`TriggerDown` と手に持つコントローラーで、この射出口がどう撃つか。 |
| `shotSpeed` | 25 | m/秒。 |
| `maxRange` | 30 | m。 |
| `castRadius` | 0.05 | 当たり判定の太さ（m）。 |
| `preFireClip` / `postFireClip` | 空 | 射出口を指定した `_FireWith` で単発を撃つとき、または連射を始めるときの前後に流すクリップ（「撃つ前のアニメーション」を参照）。`Fire()` と `_FireVolley` はクリップを待たずにすぐ撃ちます。`preFireClip` が空のときも、すぐ撃ちます。 |
| `streamRate` | 12 | 1 秒あたりに出すパーティクルの数。 |
| `streamHitInterval` | 0.25 | 連射の当たりを記録する間隔（秒）。 |
| `streamCollide` | オン | 連射が当たりを記録するか。実行中に `_SetCollision(false)` を呼ぶと、すべての射出口でオフになります。 |
| `boneStrength` | 1 | 狙いの角度のうち、ボーンが受け持つ割合（0〜1）。 |
| `boneSmooth` / `boneMinSpeed` / `boneMaxSpeed` | 10 / 30 / 0 | 追従の速さ。`boneMaxSpeed` が 0 なら上限なし。 |

弾が当たるレイヤーは、射出口のパーティクルシステムの **Collision > Collides With** で決まります。Collision モジュールがオフでも、この値を使います。当たりの判定では、そこに入っているプレイヤーのレイヤーは無視されます（見た目のパーティクルは、Collision モジュールがオンなら、プレイヤーの体でも止まります）。弾は、rig のオーナーも含めて、プレイヤーには必ず当たります。パーティクルシステムのない射出口は、どのレイヤーにも当たりません（プレイヤーには当たります）。

rig は、開始時に射出口の値をコピーします。エディターの Play モードでは、`GunnerEmitter` を変えるとすぐに反映されます。ただし、以下のものは、次に Play したときから反映されます。

- 射出口の数
- 撃ち方
- `streamCollide`
- Target Rotation Transform の一覧
- 連射の `streamRate`・`maxRange`・`shotSpeed`
- パーティクルシステムの Collision モジュールのオン・オフ

確実に反映させるには、Play し直してください。実行中に連射の当たり判定を切り替えるには、`_SetCollision(on)` を使います。

連射を 1 本の線につなぐには、射出口のパーティクルシステムで Trails をオンにし、**Trails > Mode** を Ribbon にします。Trails がオフのときや、Mode が Particles のときは、つながりません。線の太さは、パーティクルシステム自身の **Trails > Width over Trail** で決まり、このカーブが線全体にかかります。止めてすぐに連射を始め直すと、前の連射で最後に出たパーティクルとつながります。単発が連射と同じパーティクルシステムを使っていると、Mode が Ribbon の間は単発に軌跡が残りません。共有しないか、Mode を Particles にしてください。連射する射出口どうしで 1 つのパーティクルシステムを共有すると、Ribbon が射出口をまたいでつながってしまいます。射出口ごとに 1 つずつ用意してください。

### ボーン

- **ボーンに追従させる** — 射出口の GameObject に VRC Position Constraint を追加し、Source にボーンを入れます。このコンストレイントは射出口の位置だけを動かし、回転は狙いに任せるので、射出口を自身の Target Rotation Transform の 1 行目に入れたままにできます。一覧に入れた Transform には、VRC Parent Constraint を使わないでください。狙いを上書きしてしまいます。
- **初期の向き** — 初期の向きは、射出口の親（たとえば体）と一緒に回ります。ただし、アニメーションでしか回らないボーンとは一緒に回りません。そうしたボーンに合わせるには、そのボーンを Target Rotation Transform の一覧に加えるか、ボーンの下に子の GameObject を置いて 1 行目に使います（コンストレイントは要りません）。
- **連動するボーン** — 2 行目以降は、狙いと一緒に回ります。2 行目が先端のボーンで、3 行目以降はその祖先でなければなりません。狙いの角度はボーンに均等に割り振られ、各ボーンが回るのは、その行の上限までです。回るのは、ボーンの追従がオンの間です（`boneFollow`、`BoneFollowOn`）。`boneStrength` と追従の速さは、射出口ごとに 1 組です。

各射出口の Target Rotation Transform の一覧とボーンの欄は、その射出口にだけ効きます。複数の射出口が先端のボーンを共有しているときは、ボーンは一度に 1 つの射出口にだけ従います。従うのは、ボーンが回り始めた時点で狙う射出口の組に入っているもののうち、番号がいちばん小さい射出口です。ボーンが初期の向きに戻るまで、その射出口が受け持ち続けます。その間、同じボーンのほかの射出口も同じ方向を向きます。

### 内蔵の音と着弾のパーティクル

`GunnerController` だけで、発射音と着弾音を鳴らし、当たった点でパーティクルを噴き出せます。どれも `GunnerEmitter` ごとに設定します。どの端末も、発射と当たりのイベントからこれらを再生するので、同期するものは増えません。

| 欄 | 既定値 | 意味 |
|---|---|---|
| `fireSource` / `impactSource` | 空 | 鳴らす AudioSource。音量、ピッチ、届く範囲は AudioSource で設定します。空 = 鳴らさない。 |
| `fireClip` / `impactClip` | 空 | 鳴らす前に AudioSource に入れるクリップ。空 = AudioSource にもともと入っているクリップ（複数の射出口で AudioSource を共有しているときは、最後に入れられたクリップ）。 |
| `fireMinInterval` / `impactMinInterval` | 0 | 音が鳴っている間は、再生位置（AudioSource の `time`）がこの秒数に達するまで、次の音を飛ばします。鳴り終わっていれば、次の音は鳴ります。0 = 毎回鳴らし直す。たとえば `impactMinInterval` を 0.08 にすると、連射の音が騒がしくなりすぎません。 |
| `impactParticle` | 空 | 当たった点で噴き出すパーティクル（シミュレーション空間は World、+Z = 飛び散る向き）。空 = なし。 |
| `impactBurst` | 1 | 1 回の当たりで出すパーティクルの数（1 以上）。 |

- 発射音の AudioSource は、置いた場所で鳴ります（連射の開始では、狙う射出口の組のうち、発射音の AudioSource を持つ最初の Stream の射出口のものを使います）。射出口の近くに置いてください。着弾音の AudioSource とパーティクルは、当たった点へ動かされます。着弾音の AudioSource は、rig の部品とは別の、専用の GameObject に付けてください。rig の部品と同じ GameObject に付けると、その部品も一緒に動いてしまいます。1 つの AudioSource が鳴らす音は一度に 1 つで、次の音が来ると鳴らし直します。後から入室した人のために復元した記録（`fireReplay`、`hitReplay`）と、当たった相手がいなくなった当たり（`!hitResolved`）は、音を鳴らさず、パーティクルも出しません。
- 連射の間に発射音を繰り返すことはありません。発射音が鳴るのは、連射の開始のときだけです。
- 1 か所から 2 種類の弾を撃つには（たとえば口から弾と糸を撃つ）、そこに `GunnerEmitter` を 2 つ、別々の GameObject に置きます。同じ Transform を 2 つの射出口の 1 行目に入れないでください。毎フレーム、互いの狙いを上書きし合います。
- `TriggerDown()` と、`emitter = -1` にした手に持つコントローラーは、狙う射出口の組のすべての射出口から、それぞれの撃ち方で一度に撃ちます。`Fire()` が撃つのは、Single の射出口だけです。1 種類だけを撃つには、`_FireWith(emitter, payload)` を使うか、`_SetAimEmitters(mask)` / `GunnerHandController.useEmitters` で狙う射出口の組を絞ります。
- 手に持つコントローラー（`GunnerHandController`）は、手に持っている物の正面にある、その `emitter` の射程（`maxRange`）だけ離れた点を狙います（距離は 1 m 以上）。`emitter = -1` のときは、射出口 0 の射程を使います。射出口の番号を入れたときは、それを持っている間、その射出口だけが狙って撃ちます（`useEmitters` は無視されます）。
- Udon では、実行中に `VRC_SpatialAudioSource` を追加できません。エディターで AudioSource に追加しておいてください。

### 撃つ前のアニメーション

rig に `fireAnimator` を設定し、各射出口に `preFireClip`（必要なら `postFireClip` も）を設定して、rig の **Sync Animator**（「Animator にそろえる」）を押します。すると、`_FireWith(emitter, payload)` で射出口の番号を指定した単発はクリップを流し、クリップの Animation Event が `_AnimFire` を呼んだとき（`SendCustomEvent`）に撃ちます。クリップは撃ったあとも最後まで流れるので、クリップのうちイベントより後ろの部分が、元に戻るまでの待ち時間になります。`GunnerAutoAim` も、それまで狙いと、連動するボーンの向きを保ちます。いずれかの撃つ前のクリップが流れている間は、撃つ前のクリップを持つ射出口への新しい `_FireWith` は無視されます。イベントのないクリップ（またはイベントが届かないクリップ）は、弾を撃たずに終わります。`postFireClip` の途中で新しく撃つと、`postFireClip` は途中で打ち切られます。元の姿勢への切り替えは一瞬なので、`postFireClip` は元の姿勢で終わるようにしてください。`preFireClip` のない射出口は、すぐに撃ちます。`Fire()`、`_FireWith(-1, payload)`、`_FireVolley` は一斉射撃なので、クリップを待たずにすぐ撃ちます。`TriggerDown()` の単発と、手に持つコントローラー（`GunnerHandController`）の `emitter` を -1 にしたときも、一斉射撃と同じくすぐ撃ちます。

連射の開始（`StartStream`、`_StartStreamWith`）も同じように待ちます。狙う射出口の組の Stream の射出口のうち、撃つ前のクリップを持つ最初の 1 つのクリップを待ち、`_AnimFire` で連射を始めます。連射は、クリップと `postFireClip` が終わったあとも続きます。合図の前に `StopStream()` を呼ぶと、連射の開始は取り消されます（クリップは最後まで流れます）。ほかの撃つ前のクリップが流れている間の連射の開始は、単発と同じ決まりに従います。その射出口に撃つ前のクリップがあれば無視され、なければすぐに始まります。ほかの端末では、合図の時点で連射が始まって見えます。

rig はクリップの長さを実時間で待つので、Animator の速さは 1 のまま（Update Mode も Normal のまま）にしてください。`_AnimFire` の Animation Event は、クリップの終わりより前に置いてください。イベントのないクリップでは、弾を撃ちません。クリップが 2 回流れることもあります。

- **Sync Animator** は、`fireAnimator` の Animator Controller の中で、名前が `Gunner_` で始まるレイヤーと、`GunnerPre` で始まるパラメーターをすべて作り直します。クリップを持つ射出口ごとに bool の `GunnerPre<n>` を 1 つ、撃つ前のクリップごとにレイヤーを 1 つ作ります。各レイヤーには、そのクリップが動かすオブジェクトの Avatar Mask を付け、コントローラーの中に保存します。ほかのレイヤーとパラメーターには触れません。`Gunner_` のレイヤーは、最初の 1 つがあった位置に戻ります。自分で作ったレイヤーの中での位置を保つには、`Gunner_` のレイヤーをまとめて置いてください。作られたレイヤーを編集しても、次に押したときに失われます。調整はクリップのほうで行ってください。
- 射出口を足したとき、外したとき、並べ替えたとき、またはクリップを変えたときは、もう一度押してください。押すまで、rig の点検が警告を出します。
- 体の同じ部位を動かす射出口には、同じ `preFireClip` を入れてください。それらは 1 つのレイヤーを共有します。クリップが違うと、上にあるレイヤーが優先されます。
- Override Controller には対応していません。
- rig は `fireAnimator` と同じ GameObject に置いてください。Animation Event が届くのは、その GameObject だけです。ほかの場所に置くと `_AnimFire` が届かず、弾を撃たずにクリップだけが流れます（2 回流れることもあります）。
- 各射出口は、`preFireClip` をほかの射出口と共有しているときも、自分の `postFireClip` を流します。

## 自動照準（`GunnerAutoAim`）

`GunnerAutoAim` は、足が箱の中にあるプレイヤーを、rig に狙わせて撃たせます。

設定の手順:

1. 空の GameObject を作ります（たとえば `SenseZone`）。rig の子でも構いませんが、rig 自身の GameObject は使わないでください。
2. `BoxCollider` と `GunnerAutoAim` を追加します。BoxCollider は無効にしてください。追加したばかりの BoxCollider は有効で、トリガーでもないので、壁のようにプレイヤーを止めてしまいます。読むのは Center と Size だけなので、無効にしても構いません。
3. **箱は、プレイヤーの足が入る位置に置き、底を床より下まで伸ばしてください。** 確かめるのは、各プレイヤーの足の位置（`GetPosition()`）だけです。箱が床から浮いていたり、底がちょうど床の高さにあったりすると、立っているプレイヤーを外にいると判定することがあります。
4. `rig` を設定します。`zone` を空のままにすると、同じ GameObject の BoxCollider を使います。
5. **`GunnerAutoAim` だけが動かす rig を使ってください。** ほかのもの（手に持つコントローラーや別のスクリプト）が rig のオーナー権を取ると、その端末の `GunnerAutoAim` が自動で狙って撃ち始めます。

| 欄 | 既定値 | 意味 |
|---|---|---|
| `rig` | 空 | 動かす `GunnerController`。 |
| `zone` | 空 = この GameObject の BoxCollider | 箱。 |
| `interval` | 0.2 | 的と狙いを更新する間隔（秒）。 |
| `fireInterval` | 3 | 撃つ間隔（秒）。ある `_FireWith` から次の `_FireWith` までを数えます。撃つ時刻の `interval` 1〜2 回分前から狙い始めます。撃つ前のクリップがこれより長いと、次の弾はクリップが終わるまで待ちます。 |
| `aimHeight` | 0.7 | 狙う高さ。的の目の高さに対する割合です。 |
| `emitterSwitches` | 空 | 射出口ごとの印の GameObject を、射出口の順に並べます。印が非アクティブの射出口は使いません。印が空の射出口と、一覧に印の行がない射出口は、常に使います。使える射出口がなければ撃ちません。 |
| `firePayloads` | 空 | 射出口ごとの payload（`_FireWith` に渡す整数）を、射出口の順に並べます。要素のない射出口では 0 を渡します。射出口を並べ替えたり外したりすると番号が変わるので、そのときはこの配列も並べ直してください。 |

しくみ:

- 狙って撃つのは、rig のオーナーだけです（`_FireWith` は rig のオーナー権を取るので、すべての端末に撃たせると、オーナー権を奪い合ってしまいます）。撃つ時刻の `interval` 1〜2 回分前から、足が箱の中にあるプレイヤーのうち箱の中心に最も近い人を選び、次に、使える射出口（`emitterSwitches` を参照）のうちその人を狙う点に最も近いものを選びます（壁と射程は確かめません）。そして `_SetAimEmitters(1 << emitter)` と `_SetAimTarget(point)` を呼び、`fireInterval` が過ぎたら `_FireWith(emitter, firePayloads[emitter])` を呼びます。それ以外のときと、箱の中に誰もいないときは、`ResetAim()` と `_SetAimEmitters(-1)` を 1 回呼び、射出口を初期の向きに戻します。撃つ前のクリップが終わるまでは（撃ったあとも）、狙いを保ちます。
- この端末が rig のオーナーになると、`fireInterval` だけ待ってから最初の弾を撃ち、その後も撃ち続けます。オーナーでない端末は、撃つことも rig のオーナー権を取ることもしません。オーナーでなくなったときは、`ResetAim()` と `_SetAimEmitters(-1)` で自分の端末の狙いだけを戻します。この 2 つの呼び出しは、rig のオーナー権を取らず、同期もしません。これで、新しいオーナーの同期した狙いが見えるようになります。
- テレポートしたプレイヤー、リスポーンしたプレイヤー、座っているプレイヤーも、その時点の足の位置で判定します。
- rig のオーナー（オーナーの端末のローカルプレイヤー）も、的に選ばれることがあり、弾も当たります。
- スイッチで射出口を切り替えるには、`emitterSwitches` に空の GameObject を入れ、スイッチでそれらをオン・オフします（たとえば、LuraSwitch2 の ModeSwitch の `targets` に印を入れます）。射出口のまとまり（口、糸いぼ）ごとにスイッチを 1 つ使い、`GunnerAutoAim` は rig ごとに 1 つにしてください。印は、親がアクティブのままの場所に置いてください。たとえば UI のパネルの下に置くと、パネルを閉じたときにそれらの射出口がオフになり、自動照準が撃たなくなります。
- 狙いが同期するのは、rig が狙いを同期している間だけです（連動するボーンがあってボーンの追従がオンのとき、またはこの端末で連射を始めたとき）。ボーンの追従がオフのときは、ほかの端末からは射出口が初期の向きのまま見えますが、弾は記録された点へ飛びます。

## はじめての使い方

1. 空の GameObject を作り、`GunnerController` を追加します。VRC Object Sync と同じ GameObject には置けないので、一緒に使うときは、VRC Object Sync のある GameObject の子に置いてください。
2. 射出口ごとに rig の子の GameObject を作り、`GunnerEmitter` を追加します。インスペクターで、各点検の **Fix**（「直す」）を押します。これで、射出口が自分の Target Rotation Transform の 1 行目に入り、その下に `Shot` のパーティクルが追加され、rig の **Emitters**（「射出口」）の一覧に加わります。撃ちたい向きに +Z が向くように回してください。
3. 発射音・着弾音と着弾のパーティクルを使うには、各 `GunnerEmitter` に AudioSource と着弾のパーティクルを設定します。それ以外のことには、`GunnerHitReceiver` を継承した自作の受け手を追加します。
4. 自分のスクリプトから `TriggerDown()` / `TriggerUp()` を呼びます。
5. **Tools > Gunner > Check Window** を開き、一覧に出たものを直します。

サンプルのプレハブ（`Prefab/GunnerController.prefab`、`Prefab/GunnerHandController.prefab`）とシーン（`Scene/Gunner.unity`）が入っています。

## エディターの機能

インスペクターの一覧は、VRC Constraint の Sources と同じように使えます。対象は Emitters、Receivers、Moving objects（「射出口」「受け手」「動く物」）と、Target Rotation Transform の一覧です。ドラッグで並べ替え、+ で空の行を足し、- で選んだ行を外します。複数のオブジェクトを選んでいる間は編集できません。

**Tools > Gunner > Check Window** は、開いているシーンのすべての UdonSharp コンポーネントの問題を一覧にします。行をクリックするとそのオブジェクトが選択され、**Fix** で直せるものを直します。同じ点検は、各インスペクターにも出ます。

### 言語

インスペクターと Check Window の下に **Language**（「言語」）のポップアップがあり、Follow the editor（「エディタに合わせる」）、日本語、English から選べます。選んだものは EditorPrefs に保存されます。

## ほかのパッケージから拡張する

次の 2 つは、どちらも `Mecaota.Gunner.EditorTools` 名前空間にあります。`[InitializeOnLoad]` の静的コンストラクターから呼んでください。

- `GunnerChecks.Register(IGunnerCheckProvider)`: 自分のコンポーネントの点検を足します。点検はインスペクターと Check Window に出ます。
- `GunnerL10n.AddTable("Packages/<your.package>/Editor/strings.tsv")`: 自分の文言の表を足します。表はタブ区切りで、列は `key`、`ja`、`en` です。キーを `<key>.tip` にした行が、`<key>` のツールチップになります。後から足した表が、先の表の同じキーを上書きします。

## 変更履歴

すべての版の変更は [CHANGELOG.md](CHANGELOG.md) を参照してください。

## 0.20.0 での変更

既定の動きが変わります（詳しくは CHANGELOG.md を参照）。

- プレイヤーに当たった単発の弾を、届いた瞬間に、撃たれた本人の端末で確かめ直すようにしました（`recheckOnImpact`、既定でオン）。体が外れていれば、その端末では `_OnHit` も `_OnHitGone` も呼ばれません。ほかの端末では、これまでどおり当たりになります。前の動きに戻すには、rig で `recheckOnImpact` をオフにしてください。

## 0.19.0 での変更

互換性のない変更です（すべては CHANGELOG.md を参照）。

- 連射は、いつも当たり続けるようにしました。`GunnerEmitter.streamHitMode` と、`GunnerController.HitOnce`・`HitKeep` を削除しました。「1回で止める」にしていた射出口も、パーティクルが何かに触れている間、`streamHitInterval` ごとに当たりを記録します。最初の当たりで、飛んでいるパーティクルが消えることもなくなりました。削除した定数を使っているスクリプトは直してください。
- 射出口のパーティクルシステムで Collision モジュールを入れていると、パーティクルが壁で止まるようになりました。**Collides With** のレイヤーによっては、撃つ人の体でも止まります。
- 手に持つコントローラー（`GunnerHandController`）で「当たるとき」を「離してから」にしていると、離したあとも `streamHitInterval` ごとに当たるようになりました。
- `preFireClip` のある射出口の連射は、単発と同じく撃つ前のクリップを待ち、`_AnimFire` の合図で始まるようにしました。
- 連射を始め直しても、`_SetCollision(true)` で当たり判定を入れ直しても、当たりの間隔は数え直しません。押し直したあとの最初の当たりは、最大で `streamHitInterval` だけ遅れることがあります。

## 0.18.0 での変更

互換性のない変更です（すべては CHANGELOG.md を参照）。`GunnerRig` を `GunnerController` に改名し、`GunnerStream` をそこへ統合しました。射出口の `pivot`、`linkBones` と可動域は、1 つの Target Rotation Transform の一覧になりました。古い値を移すには、Check Window で各射出口の **Fix** を押してください。`GameObject > Gunner` のメニューは削除しました。コンポーネントは手で追加してください（「はじめての使い方」を参照）。射出口は VRC Position Constraint でボーンに追従します（「ボーン」を参照）。

- 可動域の「0 なら 60」をやめました。0 は「回さない」です。
- `GunnerController` の公開メソッド `_KeepCast`・`_CastPath`・`_CastDistance`・`_StreamRate`・`_StreamHitMode`・`_StreamHitInterval`・`_StreamHit` と、エディターの `GunnerSetup` の static メソッドを削除しました。

## 0.17.0 での変更

互換性のない変更です（すべては CHANGELOG.md を参照）。

- `GunnerEmitter.streamCollide` が `bool` になりました。int で書いているスクリプトは、`true` か `false` に直してください。
- 同じ先端のボーンを持つ射出口でも、`linkBones` とボーンの設定が射出口ごとに効くようになりました。これまで隠れていた値が効くので、動きが変わることがあります。古い手順のとおり、番号がいちばん小さい射出口だけに設定していた場合は、同じ先端のボーンを持つほかの射出口にも写してください（0.18.0 以降は、Target Rotation Transform の一覧の 2 行目以降です）。
- 撃つ前のクリップは、撃ったあとも最後まで流れ、流れている間は `_FireWith` を受け付けません。`_AnimFire` の Animation Event は、クリップの途中に置いてください。イベントより後ろの部分が、元に戻るまでの待ち時間になります（「撃つ前のアニメーション」を参照）。最終フレームに置くと、クリップ 1 本分遅れて抜け、連射では撃つのを止めるまで詰まりました（0.18.1 で直りました）。既存の Animator Controller は、rig の「Animator にそろえる」を押し直してください。

## 0.16.0 での変更

互換性のない変更です（すべては CHANGELOG.md を参照）。必要な Unity を 6000.0.67f1 に上げました。

- `GunnerEmitter.streamJoin` を削除しました。連射がつながるのは、射出口のパーティクルシステムの Trails がオンで、**Mode** が Ribbon のときだけです。
- `GunnerAutoAim` の `recheckInterval` を削除しました。足元だけを調べるようになったので、箱が足元を含み、底が床より下まであるかを確かめてください。
- `GunnerAutoAim` の `emitterMask` を `emitterSwitches` に置き換えました。この欄の値は、更新すると失われます。
- `fireAnimator` を入れていても、`preFireClip` が空の射出口は `_AnimFire` を待たずにすぐ撃つようになりました。撃つ前のレイヤーを手で作っていた場合は、射出口にクリップを入れて「Animator にそろえる」を押してください。生成したら、同じパラメーターを使う手作りのレイヤーは消してください。残すと二重に動きます。

## 0.15.0 での変更

互換性のない変更です。射出口は 1 つずつ `GunnerEmitter` コンポーネントになり、rig の射出口ごとの配列はなくなりました。射出口は `rig/muzzles` の下に置き、VRC Parent Constraint でボーンに追従します。古い値は、更新すると失われます。先に控えておき、CHANGELOG.md の移行手順を参照してください。

```
Spider                (Animator を持つ)
├─ Armature            (ボーンはここにある)
└─ GunnerRig
   └─ muzzles
      └─ mouth      GunnerEmitter + VRC Parent Constraint (source: ボーン)
         └─ Pivot   pivot。狙いはこれを回す
```

## 0.14.0 での変更

互換性のない変更です。`GunnerAutoAim` の `switchWait` を削除しました。この欄の値は、更新すると失われます。`GunnerAutoAim` は撃つ直前にだけ狙うようになりました。

## 0.13.0 での変更

互換性のない変更です。`fireMode` を、射出口ごとの `fireModes` に置き換えました。`fireMode` を Stream にしていた rig は、射出口のカードごとに Stream を設定し直してください（CHANGELOG.md を参照）。`Fire()` と `_FireWith(-1, payload)` は、Stream の射出口からは撃たなくなりました。手に持つコントローラー（`GunnerHandController`）は、手に持っている物を向けた先を狙うようになりました。スティックでの照準、`GunnerStickAim`、`_SetAimAngles` は削除しました。

## 0.12.0 での変更

互換性のない変更です。`hitPlayers`、`excludeOwner`、`aimMaxAngle`、`streamCollide` を削除しました。弾は、rig のオーナーも含めて、プレイヤーには必ず当たります。照準の上限と連射の当たり判定は、射出口ごとにカードで設定します（CHANGELOG.md を参照）。各カードには、発射音と着弾音のクリップも入れられます。

## 0.11.0 での変更

互換性のない変更です。rig の欄の大半を射出口のカードへ移しました。古い値は、更新すると失われます。更新の前に控えておき、設定し直してください（CHANGELOG.md の移行手順を参照）。

- 音: 各カードに、発射音と着弾音の AudioSource を 1 つずつ入れます。クリップ、音量、届く範囲は AudioSource で設定します。
- 弾の速さ、射程、弾の半径、連射の欄、ボーンの連動の値は、射出口ごとに設定します。弾は、各射出口のパーティクルシステムの **Collision > Collides With** にあるレイヤーに当たります（`hitMask` は削除しました）。パーティクルシステムのない射出口は、オブジェクトに当たらなくなりました。セットアップ用のツールが作る弾のパーティクルと、サンプルのシーンのものは、レイヤー 2（Ignore Raycast）と 13（手に持つ球）を除いています。プレハブのものは、レイヤー 2 だけを除いています。
- 射出口のカードと、連動するボーンを、1 つずつ枠で囲んで表示します。射出口は、カードの **Remove** で外します。
- 数値の欄の JSON の書き出しと読み込みは、`GunnerValueSchemas.Register` も含めて削除しました。

## 0.10.0 での変更

互換性のない変更です。発射音と着弾音、その音量、着弾のパーティクルを、射出口ごとに設定するようにしました（`fireClips`、`impactClips`、`fireVolumes`、`impactVolumes`、`impactParticles`、`impactBursts`）。0.9.0 で設定した値は、更新すると失われます。各射出口のカードで設定し直してください（CHANGELOG.md を参照）。

## 0.8.0 での変更

削除と整理です（すべては CHANGELOG.md を参照）。`GunnerSounds` は削除しました。rig に内蔵された音を使ってください。連射の線の太さの欄は削除しました。代わりに、各パーティクルシステムの Trails > Width over Trail を設定してください。

## 0.6.0 での変更（0.8.0 に含めて公開）

- `GunnerAutoAim`: 足が箱の中にあるプレイヤーを狙って撃ちます（「自動照準」を参照）。
- `GunnerRig` に発射音と着弾音を内蔵しました（「内蔵の音と着弾のパーティクル」を参照）。クリップが空なら、これまでと同じく鳴りません。`GunnerSounds` は変わりません。両方にクリップを入れると、2 回鳴ります。

## 0.5.0 での変更

- `streamWidthScales`: 射出口ごとの、連射の線の太さの倍率（空 = 1 倍で、これまでと同じ）。
- `streamClearOnHit`: 「Stop at first hit」のとき、最初の当たりでその射出口の飛んでいるパーティクルと軌跡を消すかを選びます（既定は `true` で、これまでと同じ。`false` にすると、続いている線が途切れません）。

## 0.4.0 での変更（非公開の版）

- 連動するボーンの追加: `linkExtraBones` / `linkExtraEmitter` で、連動に親のボーンを加えます。狙いの角度を均等に割り振るので、どのボーンも同じだけ回ります。`chainYawLimit` / `chainPitchUpLimit` / `chainPitchDownLimit` で、ボーンチェーン全体の上限を決めます。
- 射出口ごとの照準の上限: `aimMaxAngles`。
- 射出口の組: `_SetAimEmitters(mask)` で、狙い・連射・一斉射撃に使う射出口を選びます。`GunnerHandController.useEmitters` は、手に持っている間これを設定します。
- `_FireVolley(payload, mask, offsets)`: 射出口のマスクと、射出口ごとの角度のずれを指定する一斉射撃。
- `_OnFire` の `firePayload`。
- `_SolveWithin`、`_SolveFrom`、`_SolveNearest` と `solveCasts`。
- なめらかな追従: `boneMaxSpeed` で、追従して回る速さに上限を付けます。
- 数値の欄の JSON の書き出しと読み込み。

## ライセンス

MIT（`LICENSE` を参照）。
