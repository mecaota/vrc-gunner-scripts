// 射出口選択ロジック・射出口ごとの照準角度制限 (turnLimits[0])・照準対象マスク (_SetAimEmitters)・極付近のジンバル抑制を Unity 非依存で検証する。
// 照準制約とジンバル抑制・一斉射判定は GunnerController.cs の Wish / AimLimit / _SetAimEmitters / _FireVolley / StepLinks / SteadyUp に準拠する。
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;

namespace Mecaota.Gunner.Tests.Models
{
    public static class EmitterSelectTest
    {
        const float Deg = (float)(Math.PI / 180.0);
        const float FlipPitch = 80f;

        static float UAngle(Vector3 a, Vector3 b)
        {
            float den = (float)Math.Sqrt(a.LengthSquared() * b.LengthSquared());
            if (den < 1e-15f) return 0f;
            float d = Math.Max(-1f, Math.Min(1f, Vector3.Dot(a, b) / den));
            return (float)Math.Acos(d) / Deg;
        }

        // テスト用の簡易 GunnerController 選択モデル
        class Rig
        {
            public Vector3[] pos;
            public Vector3[] rest;      // 初期向き (ワールド空間の単位ベクトル)
            public float[] aimMaxAngles;
            public float maxRange = 30f;
            public List<(Vector3 c, float r)> walls = new List<(Vector3, float)>();
            public Vector3 solveDir;
            public float solveDistance;
            public int solveCasts;
            public int aimEmitters;

            public int Count => pos.Length;

            public bool Blocked(Vector3 o, Vector3 d, float dist)
            {
                foreach (var w in walls)
                {
                    float t = Vector3.Dot(w.c - o, d);
                    if (t < 0f || t > dist) continue;
                    if (Vector3.DistanceSquared(o + d * t, w.c) < w.r * w.r) return true;
                }
                return false;
            }

            public float AimLimit(int i) => aimMaxAngles[i];

            // 比較用の従来型角度優先選択モデル (固定角度上限 limit を使用)
            public int OldSolveFor(Vector3 point, float limit, out Vector3 dirOut)
            {
                int best = -1; float bestAngle = 1e9f; dirOut = default;
                for (int i = 0; i < Count; i++)
                {
                    Vector3 to = point - pos[i]; float dist = to.Length();
                    if (dist < 0.0001f || dist > maxRange) continue;
                    Vector3 dir = to / dist;
                    float angle = UAngle(rest[i], dir);
                    if (angle > limit || angle >= bestAngle) continue;
                    if (Blocked(pos[i], dir, dist)) continue;
                    best = i; bestAngle = angle; dirOut = dir;
                }
                return best;
            }

            public int SolveWithin(Vector3 point, float maxAngle)
            {
                solveCasts = 0;
                int best = -1; float bestAngle = 1e9f;
                for (int i = 0; i < Count; i++)
                {
                    Vector3 to = point - pos[i]; float dist = to.Length();
                    if (dist < 0.0001f || dist > maxRange) continue;
                    Vector3 dir = to / dist;
                    float angle = UAngle(rest[i], dir);
                    float limit = maxAngle > 0f ? maxAngle : AimLimit(i);
                    if (angle > limit || angle >= bestAngle) continue;
                    solveCasts++;
                    if (Blocked(pos[i], dir, dist)) continue;
                    best = i; bestAngle = angle; solveDir = dir; solveDistance = dist;
                }
                return best;
            }

            public bool SolveFrom(int e, Vector3 point)
            {
                solveCasts = 0;
                if (e < 0 || e >= Count) return false;
                Vector3 to = point - pos[e]; float dist = to.Length();
                if (dist < 0.0001f || dist > maxRange) return false;
                Vector3 dir = to / dist;
                if (UAngle(rest[e], dir) > AimLimit(e)) return false;
                solveCasts = 1;
                if (Blocked(pos[e], dir, dist)) return false;
                solveDir = dir; solveDistance = dist;
                return true;
            }

            public int SolveNearest(Vector3 point, int keep, float keepMargin)
            {
                solveCasts = 0;
                var sd = new float[Count];
                int candidates = 0;
                for (int i = 0; i < Count; i++)
                {
                    sd[i] = -1f;
                    Vector3 to = point - pos[i]; float dist = to.Length();
                    if (dist < 0.0001f || dist > maxRange) continue;
                    if (UAngle(rest[i], to / dist) > AimLimit(i)) continue;
                    sd[i] = i == keep ? Math.Max(dist - keepMargin, 0f) : dist;
                    candidates++;
                }
                for (int n = 0; n < candidates; n++)
                {
                    int pick = -1;
                    for (int i = 0; i < Count; i++) { if (sd[i] < 0f) continue; if (pick < 0 || sd[i] < sd[pick]) pick = i; }
                    if (pick < 0) break;
                    sd[pick] = -1f;
                    Vector3 span = point - pos[pick]; float length = span.Length(); Vector3 way = span / length;
                    solveCasts++;
                    if (Blocked(pos[pick], way, length)) continue;
                    solveDir = way; solveDistance = length;
                    return pick;
                }
                return -1;
            }

            public void SetAimEmitters(int mask)
            {
                int all = Count >= 16 ? 0xFFFF : (1 << Count) - 1;
                int m = mask & all;
                if (m == all) m = 0;
                aimEmitters = m;
            }

            public static bool InAim(int i, int mask) => mask == 0 || (mask & (1 << i)) != 0;

            // _FireVolley が発射対象とする射出口一覧 (mask と aimEmitters の論理積)
            public List<int> VolleyEmitters(int mask)
            {
                var list = new List<int>();
                for (int i = 0; i < Count; i++) if ((mask & (1 << i)) != 0 && InAim(i, aimEmitters)) list.Add(i);
                return list;
            }
        }

        // 前後 2 射出口モデル (ローカル +X が正面、+Y が上)。射出口 0 (後方) は水平から下向き 50 度、射出口 1 (前方) は正面水平向き。
        static Rig TwoEmitterRig(float buttLimit, float mouthLimit, bool perEmitter)
        {
            var r = new Rig();
            r.pos = new[] { new Vector3(-0.55f, 0.30f, 0f), new Vector3(0.55f, 0.40f, 0f) };
            r.rest = new[] { Vector3.Normalize(new Vector3(-(float)Math.Cos(50 * Deg), -(float)Math.Sin(50 * Deg), 0f)), Vector3.UnitX };
            r.aimMaxAngles = perEmitter ? new[] { buttLimit, mouthLimit } : new[] { 60f, 60f };
            return r;
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            void Check(string name, bool ok, string detail = "")
            {
                if (!ok) fails++;
                sb.AppendLine($"{name}: {detail} {(ok ? "OK" : "NG")}");
            }
            var rnd = new Random(12345);
            Vector3 RandPoint() => new Vector3((float)(rnd.NextDouble() * 12 - 6), (float)(rnd.NextDouble() * 4 - 1), (float)(rnd.NextDouble() * 12 - 6));

            // 1. 既定値 60 度での選択モデル比較: 角度上限 0 指定 (AimLimit 参照) の SolveWithin と固定上限 60 度の OldSolveFor が一致することを検証
            {
                var r = TwoEmitterRig(0, 0, false);
                r.walls.Add((new Vector3(1.5f, 0.8f, 0.5f), 0.4f));
                int diff = 0;
                for (int k = 0; k < 5000; k++)
                {
                    var p = RandPoint();
                    int a = r.OldSolveFor(p, 60f, out var da);
                    int b = r.SolveWithin(p, 0f);
                    if (a != b || (a >= 0 && !da.Equals(r.solveDir))) diff++;
                }
                Check("既定値で _SolveFor が元と同じ(5000点)", diff == 0, $"違い {diff} 件");
            }

            // 2. 明示角度指定の比較: SolveWithin(p, maxAngle) と OldSolveFor(p, maxAngle) が一致することを検証
            {
                var r = TwoEmitterRig(0, 0, false);
                int diff = 0;
                foreach (float use in new[] { 30f, 90f, 120f })
                {
                    for (int k = 0; k < 2000; k++)
                    {
                        var p = RandPoint();
                        int b = r.SolveWithin(p, use);
                        var db = r.solveDir;
                        int a = r.OldSolveFor(p, use, out var da);
                        if (a != b || (a >= 0 && !da.Equals(db))) diff++;
                    }
                }
                Check("_SolveWithin = 元の _SolveFor をその角度で解いた結果", diff == 0, $"違い {diff} 件");
            }

            // 3. Wish による照準円錐クランプと射出口別 turnLimits[0] の検証 (0 / 20 / 40 / 60 / 80 度)
            {
                var sbLine = new StringBuilder();
                bool ok = true;
                foreach (float aim in new[] { 0f, 20f, 40f, 60f, 80f })
                {
                    // 初期向き +Z から水平方向へ aim 度
                    Vector3 rest = Vector3.UnitZ;
                    Vector3 w = new Vector3((float)Math.Sin(aim * Deg), 0, (float)Math.Cos(aim * Deg));
                    float clampDefault = Math.Min(UAngle(rest, w), 60f);    // 既定上限 60 度
                    float clampWide = Math.Min(UAngle(rest, w), 100f);      // turnLimits[0] = 100 度想定
                    float expDef = Math.Min(aim, 60f), expWide = aim;
                    if (Math.Abs(clampDefault - expDef) > 0.01f || Math.Abs(clampWide - expWide) > 0.01f) ok = false;
                    sbLine.Append($"{aim}→{clampDefault:F1}/{clampWide:F1} ");
                }
                Check("狙いの角度(既定60 / 射出口ごと100)", ok, sbLine.ToString());
                var r = TwoEmitterRig(100, 0, true);
                Check("AimLimit: [100, 0] → お尻 100、口は 0(動かない)", r.AimLimit(0) == 100f && r.AimLimit(1) == 0f,
                    $"{r.AimLimit(0)} / {r.AimLimit(1)}");
            }

            // 4. 距離ベース選択 (SolveNearest) と単一射出口判定 (SolveFrom): 前後 2 射出口モデル
            {
                var r = TwoEmitterRig(100, 100, true);
                float chest = 1.3f;
                (string name, Vector3 p, int expect)[] cases =
                {
                    ("正面 3 m", new Vector3(3f, chest, 0f), 1),
                    ("真後ろ 3 m", new Vector3(-3f, chest, 0f), 0),
                    ("真横 3 m(少し前)", new Vector3(0.3f, chest, 3f), 1),
                    ("斜め後ろ 45 度", new Vector3(-2.1f, chest, 2.1f), 0),
                    ("斜め前 45 度", new Vector3(2.1f, chest, -2.1f), 1),
                    ("真後ろ至近 0.6 m", new Vector3(-1.1f, 0.6f, 0f), 0),
                };
                foreach (var c in cases)
                {
                    int got = r.SolveNearest(c.p, -1, 0f);
                    Check("最寄り: " + c.name, got == c.expect, $"選んだ {got}(期待 {c.expect})、壁の確認 {r.solveCasts} 回");
                }
                // 真上 3 m: 前方射出口 (100 度超過) も後方射出口も照準範囲外のため候補なし (-1)
                int up = r.SolveNearest(new Vector3(0f, 3f, 0f), -1, 0f);
                float mouthUp = UAngle(r.rest[1], new Vector3(0f, 3f, 0f) - r.pos[1]);
                Check("真上 3 m", up == -1, $"選んだ {up}(口からの角度 {mouthUp:F1} 度 > 100)");
                // 最寄りの前方射出口が障害物で遮蔽された場合、次点の候補へフォールバックする検証。
                // この座標配置では胸の高さの真横が後方射出口から約 112 度となるため、後方射出口の上限を 120 度に設定して両方が届く帯域を作る。
                var rw = TwoEmitterRig(120, 100, true);
                Vector3 side = new Vector3(0.1f, chest, 3f);
                rw.walls.Add((rw.pos[1] + Vector3.Normalize(side - rw.pos[1]) * 0.5f, 0.15f));
                int got2 = rw.SolveNearest(side, -1, 0f);
                Check("口が壁でふさがれた真横 → お尻", got2 == 0 && rw.solveCasts == 2, $"選んだ {got2}、壁の確認 {rw.solveCasts} 回");
                // 照準角度外の射出口はレイキャスト前に除外される (上限 60 度では真後ろも後方射出口から約 68 度となり候補なし)
                var r60 = TwoEmitterRig(0, 0, false);
                int got3 = r60.SolveNearest(new Vector3(-3f, chest, 0f), -1, 0f);
                Check("既定60度で真後ろ胸の高さ(お尻の休みから約68度)", got3 == -1 && r60.solveCasts == 0, $"選んだ {got3}、壁の確認 {r60.solveCasts} 回");
                // SolveFrom (射出口インデックス指定の到達可否)
                bool fromMouthFront = r.SolveFrom(1, new Vector3(3f, chest, 0f));
                bool fromMouthBack = r.SolveFrom(1, new Vector3(-3f, chest, 0f));
                Check("_SolveFrom: 口から正面は届く・真後ろは届かない", fromMouthFront && !fromMouthBack);
            }

            // 5. チャタリング防止 (ヒステリシスと切り替え保持時間): 切り替え境界付近を 0.2 秒周期で往復・振動する目標に対する挙動を検証。
            //    両射出口の照準可能領域を重ねるため、後方射出口の上限は 120 度に設定する。
            {
                var r = TwoEmitterRig(120, 100, true);
                float margin = 0.2f, hold = 0.5f;
                int current = -1; float holdUntil = -1f, lastSwitch = -10f;
                int switches = 0, fastSwitch = 0;
                float minGap = 99f;
                var log = new StringBuilder();
                float t = 0f;
                // 方位角 θ (正面 0 度・後方 180 度) を 60→120→60 度へ往復させ、±3 度の高周波振動を加える
                for (int k = 0; k < 600; k++, t += 0.2f)
                {
                    float baseTheta = 90f + 30f * (float)Math.Sin(k * 2 * Math.PI / 300.0);
                    float theta = baseTheta + (k % 2 == 0 ? 3f : -3f);
                    var p = new Vector3(3f * (float)Math.Cos(theta * Deg), 1.3f, 3f * (float)Math.Sin(theta * Deg));
                    float useMargin = t < holdUntil ? 1000f : margin;
                    int got = r.SolveNearest(p, current, useMargin);
                    if (got != current)
                    {
                        if (current >= 0)
                        {
                            switches++;
                            float gap = t - lastSwitch;
                            if (gap < minGap) minGap = gap;
                            if (gap < hold - 1e-4f) fastSwitch++;
                            if (switches <= 6) log.Append($"[{t:F1}s θ{theta:F0}→{got}] ");
                        }
                        lastSwitch = t;
                        holdUntil = t + hold;
                        current = got;
                    }
                }
                // 境界付近の ±3 度振動 (0.2 秒間隔) ではヒステリシス帯を越えた時のみ切り替わる (2 往復で 4 回)
                Check("ちらつき止め(±3度の揺れ、2往復)", fastSwitch == 0 && switches == 4,
                    $"替わった回数 {switches}、最短の間隔 {minGap:F1} 秒、0.5 秒より早い切り替え {fastSwitch} 件 {log}");
                // ヒステリシス帯域幅の確認: 前後射出口との距離差が 0.2 m となる角度範囲
                float lo = 0, hi = 0;
                for (float th = 60; th <= 120; th += 0.1f)
                {
                    var p = new Vector3(3f * (float)Math.Cos(th * Deg), 1.3f, 3f * (float)Math.Sin(th * Deg));
                    float d = Vector3.Distance(p, r.pos[0]) - Vector3.Distance(p, r.pos[1]);
                    if (lo == 0 && d < margin) lo = th;
                    if (d > -margin) hi = th;
                }
                sb.AppendLine($"  参考: 替えない帯 = 正面から {lo:F1}〜{hi:F1} 度(3 m、胸の高さ)");
                // 振動なしの基準ケースでも切り替え回数は 1 往復あたり 2 回
                int current2 = -1, sw2 = 0;
                for (int k = 0; k < 600; k++)
                {
                    float theta = 90f + 30f * (float)Math.Sin(k * 2 * Math.PI / 300.0);
                    var p = new Vector3(3f * (float)Math.Cos(theta * Deg), 1.3f, 3f * (float)Math.Sin(theta * Deg));
                    int got = r.SolveNearest(p, current2, margin);
                    if (got != current2) { if (current2 >= 0) sw2++; current2 = got; }
                }
                Check("揺れなし2往復の切り替え", sw2 == 4, $"{sw2} 回(期待 4)");
                // 比較検証: ヒステリシス・保持時間なしでは連続切り替えが発生する一方、保持時間 (0.5 秒) 内は ±15 度の大きな揺れでも再切り替えを抑止する
                {
                    int cur = -1, swNone = 0, swBig = 0, fastBig = 0; float hu = -1f, ls = -10f, tt = 0f;
                    for (int k = 0; k < 600; k++, tt += 0.2f)
                    {
                        float bt = 90f + 30f * (float)Math.Sin(k * 2 * Math.PI / 300.0);
                        float th = bt + (k % 2 == 0 ? 3f : -3f);
                        var p = new Vector3(3f * (float)Math.Cos(th * Deg), 1.3f, 3f * (float)Math.Sin(th * Deg));
                        int g = r.SolveNearest(p, cur, 0f);
                        if (g != cur) { if (cur >= 0) swNone++; cur = g; }
                    }
                    cur = -1; tt = 0f;
                    for (int k = 0; k < 600; k++, tt += 0.2f)
                    {
                        float bt = 90f + 30f * (float)Math.Sin(k * 2 * Math.PI / 300.0);
                        float th = bt + (k % 2 == 0 ? 15f : -15f);
                        var p = new Vector3(3f * (float)Math.Cos(th * Deg), 1.3f, 3f * (float)Math.Sin(th * Deg));
                        int g = r.SolveNearest(p, cur, tt < hu ? 1000f : margin);
                        if (g != cur)
                        {
                            // 保持時間内の切り替えを許容するのは、現在選択中の射出口が照準範囲外または遮蔽状態になった場合のみ
                            if (cur >= 0) { swBig++; if (tt - ls < hold - 1e-4f && r.SolveFrom(cur, p)) fastBig++; }
                            ls = tt; hu = tt + hold; cur = g;
                        }
                    }
                    Check("帯より大きい揺れ(±15度): 待ちの間は、今の射出口が届く限り替わらない", fastBig == 0, $"替わった回数 {swBig}(届かなくなって替わったものを含む)、待ちを破った切り替え {fastBig} 件(参考: 余裕も待ちも無いと ±3 度で {swNone} 回)");
                }
                // 現在維持中の射出口 (keep) が照準角度外になった場合は、大きなマージン指定時でも保持せず即座に切り替える
                var rw = TwoEmitterRig(120, 100, true);
                Vector3 back = new Vector3(-3f, 1.3f, 0f);
                int got3 = rw.SolveNearest(back, 1, 1000f);
                Check("keep(口)が角度の外 → 待たずにお尻", got3 == 0, $"選んだ {got3}");
            }

            // 6. 照準対象マスク (_SetAimEmitters) と一斉射 (_FireVolley) のフィルタリング
            {
                var r = TwoEmitterRig(100, 100, true);
                var cases = new (int input, int expect)[] { (-1, 0), (0, 0), (3, 0), (1, 1), (2, 2), (4, 0), (5, 1) };
                bool ok = true; var s = new StringBuilder();
                foreach (var c in cases) { r.SetAimEmitters(c.input); if (r.aimEmitters != c.expect) ok = false; s.Append($"{c.input}→{r.aimEmitters} "); }
                Check("_SetAimEmitters の正規化(射出口2つ)", ok, s.ToString());
                r.SetAimEmitters(-1);
                var all = string.Join(",", r.VolleyEmitters(-1));
                r.SetAimEmitters(1);
                var butt = string.Join(",", r.VolleyEmitters(-1));
                var none = string.Join(",", r.VolleyEmitters(2));
                Check("一斉射 = mask かつ 狙う組", all == "0,1" && butt == "0" && none == "", $"全部[{all}] お尻だけ[{butt}] 口の mask×お尻の組[{none}]");
            }

            // 7. ジンバル抑制 (FlipPitch = 80 度、非 Wide モード側の Euler 方式): 照準上限 80 度以下では yaw 保持が発動せず、|pitch| > 80 度でのみ yaw 目標を保持する
            {
                int triggered = 0;
                for (int k = 0; k < 20000; k++)
                {
                    // 初期向き +Z から 60 度円錐内のランダム方向 (Wish クランプ後の想定範囲)
                    var w = Vector3.Normalize(new Vector3((float)(rnd.NextDouble() * 2 - 1), (float)(rnd.NextDouble() * 2 - 1), (float)(rnd.NextDouble() * 2 - 1)));
                    if (UAngle(Vector3.UnitZ, w) > 60f) continue;
                    float tp = (float)Math.Atan2(w.Y, Math.Sqrt(w.X * w.X + w.Z * w.Z)) / Deg;
                    if (tp > FlipPitch || tp < -FlipPitch) triggered++;
                }
                Check("可動域 60 度では暴れ止めが一度も効かない(2万方向)", triggered == 0, $"効いた {triggered} 件");
                // 天頂付近 (仰角 84〜89 度) で微小振動する目標に対して yaw 目標値が暴れないことを検証
                {
                    float followYaw = 30f, holdSwing = 0f, rawMin = 999f, rawMax = -999f;
                    for (int k = 0; k < 200; k++)
                    {
                        var w = Vector3.Normalize(new Vector3((float)(rnd.NextDouble() - 0.5) * 0.1f, 1f, (float)(rnd.NextDouble() - 0.5) * 0.1f + 0.05f));
                        float ty = (float)Math.Atan2(w.X, w.Z) / Deg;
                        float tp = (float)Math.Atan2(w.Y, Math.Sqrt(w.X * w.X + w.Z * w.Z)) / Deg;
                        rawMin = Math.Min(rawMin, ty); rawMax = Math.Max(rawMax, ty);
                        if (tp > FlipPitch || tp < -FlipPitch) ty = followYaw;
                        holdSwing = Math.Max(holdSwing, Math.Abs(ty - 30f));
                        followYaw = ty;
                    }
                    Check("真上付近で揺れる相手の左右の目標", holdSwing <= 1e-4f, $"暴れ止めあり 揺れ {holdSwing:F1} 度 / なし {rawMin:F0}〜{rawMax:F0} 度");
                }
                // SteadyUp の境界連続性: |pitch| = 80 度付近で保持 yaw と現在 yaw が一致していれば up ベクトルが連続する
                float maxDiff = 0f;
                foreach (float yaw in new[] { -40f, 0f, 25f, 70f })
                {
                    Quaternion turn = Euler(-79.999f, yaw, 0);
                    Vector3 dir = Vector3.Transform(Vector3.UnitZ, turn);
                    Vector3 frameUp = Vector3.Transform(Vector3.UnitY, turn);
                    // LookRotation(dir, Vector3.up) における算出後の上方向ベクトル
                    Vector3 lookUp = Vector3.Normalize(Vector3.UnitY - Vector3.Dot(Vector3.UnitY, dir) * dir);
                    maxDiff = Math.Max(maxDiff, UAngle(frameUp, lookUp));
                }
                Check("暴れ止めの境目で上の軸が連続", maxDiff < 0.05f, $"差 {maxDiff:F4} 度");
            }

            sb.AppendLine(fails == 0 ? "全部 OK" : $"NG {fails} 件");
            return sb.ToString();
        }

        static Quaternion AA(Vector3 axis, float deg) => Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), deg * Deg);
        static Quaternion Euler(float x, float y, float z) => AA(Vector3.UnitY, y) * AA(Vector3.UnitX, x) * AA(Vector3.UnitZ, z);
    }
}
