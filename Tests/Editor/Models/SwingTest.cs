// 照準上限 90 度超 (Wide モード) におけるボーン追従の動的挙動を検証する (単一ボーン、boneSmooth=12、boneMinSpeed=20°/s、照準上限=120°)。
// 従来の Yaw/Pitch 方式 (Before)、天頂反転案 (OverTop)、および採用された軸角方式 (Axis) の 3 手法を比較する。
// 計測項目: 初期追従後の最大角速度・目標誤差・20 度超誤差の発生回数・ロール角速度・終盤 1.5 秒の振れ幅。
using System;
using System.Numerics;
using System.Text;

namespace Mecaota.Gunner.Tests.Models
{
    public static class SwingTest
    {
        const float Deg = (float)(Math.PI / 180.0);
        const int Before = 0, OverTop = 1, Axis = 2;

        static float UAngle(Vector3 a, Vector3 b)
        {
            float d = Math.Max(-1f, Math.Min(1f, Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b))));
            return (float)Math.Acos(d) / Deg;
        }
        static Quaternion EulerU(float x, float y, float z) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, y * Deg) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, x * Deg) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z * Deg);
        static Vector3 Dir(float yaw, float elev) => Vector3.Transform(Vector3.UnitZ, EulerU(-elev, yaw, 0));
        static Vector3 Wish(Vector3 w, float limit)
        {
            w = Vector3.Normalize(w);
            float a = UAngle(Vector3.UnitZ, w);
            if (a <= limit) return w;
            Vector3 axis = Vector3.Cross(Vector3.UnitZ, w);
            if (axis.LengthSquared() < 1e-12f) axis = Vector3.UnitY;
            return Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), limit * Deg));
        }
        // GunnerController.AxisTurn と同等の軸角回転生成
        static Quaternion AxisTurn(float yaw, float pitch)
        {
            float angle = (float)Math.Sqrt(yaw * yaw + pitch * pitch);
            if (angle < 0.000001f) return Quaternion.Identity;
            return Quaternion.CreateFromAxisAngle(new Vector3(-pitch / angle, yaw / angle, 0f), angle * Deg);
        }

        struct Result { public float maxErr, maxSpeed, maxRollSpeed, endSpread; public int big; }

        static Result Run(Func<float, Vector3> path, float dur, int method)
        {
            float fy = 0f, fp = 0f, dt = 1f / 60f;
            var r = new Result();
            Vector3 prev = Vector3.UnitZ, prevUp = Vector3.UnitY;
            bool inBig = false;
            var tail = new System.Collections.Generic.List<Vector3>();
            float end = dur + 3f;
            for (float t = 0f; t < end; t += dt)
            {
                Vector3 v = Wish(path(Math.Min(1f, t / dur)), 120f);
                float ty, tp;
                if (method == Axis)
                {
                    float rho = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
                    ty = 0f; tp = 0f;
                    if (rho > 0.000001f) { float th = (float)Math.Atan2(rho, v.Z) / Deg; ty = th * v.X / rho; tp = th * v.Y / rho; }
                }
                else
                {
                    ty = (float)Math.Atan2(v.X, v.Z) / Deg;
                    tp = (float)Math.Atan2(v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z)) / Deg;
                    if (method == OverTop && v.Z < 0f)
                    {
                        float oy = (float)Math.Atan2(-v.X, -v.Z) / Deg;
                        float op = tp >= 0f ? 180f - tp : -180f - tp;
                        if (Math.Abs(oy - fy) + Math.Abs(op - fp) < Math.Abs(ty - fy) + Math.Abs(tp - fp)) { ty = oy; tp = op; }
                    }
                    float pole = Math.Abs(tp); if (pole > 90f) pole = 180f - pole;
                    if (method == OverTop ? pole > 80f : (tp > 80f || tp < -80f)) ty = fy;
                }
                float dy = ty - fy, dp = tp - fp;
                float left = (float)Math.Sqrt(dy * dy + dp * dp);
                float step = Math.Max(20f, left * 12f) * dt;
                if (left <= step) { fy = ty; fp = tp; } else { fy += dy * step / left; fp += dp * step / left; }
                // 射出口の前方・上方向ベクトル算出 (GunnerController.AimEmitter 準拠)
                Vector3 em, up;
                if (method == Axis)
                {
                    var q = AxisTurn(fy, fp);
                    em = Vector3.Transform(Vector3.UnitZ, q);
                    up = Vector3.Transform(Vector3.UnitY, q);
                }
                else
                {
                    var q = EulerU(-fp, fy, 0);
                    em = Vector3.Transform(Vector3.UnitZ, q);
                    up = (fp > 80f || fp < -80f) ? Vector3.Transform(Vector3.UnitY, q)
                        : Vector3.Normalize(Vector3.UnitY - Vector3.Dot(Vector3.UnitY, em) * em);
                }
                float err = UAngle(em, v);
                if (t > 1.5f)
                {
                    r.maxErr = Math.Max(r.maxErr, err);
                    r.maxSpeed = Math.Max(r.maxSpeed, UAngle(prev, em) / dt);
                    r.maxRollSpeed = Math.Max(r.maxRollSpeed, UAngle(prevUp, up) / dt);
                    if (err > 20f && !inBig) { r.big++; inBig = true; }
                    if (err < 5f) inBig = false;
                }
                if (t > end - 1.5f) tail.Add(em);
                prev = em; prevUp = up;
            }
            foreach (var d in tail) r.endSpread = Math.Max(r.endSpread, UAngle(d, tail[tail.Count - 1]));
            return r;
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            int fails = 0;
            // ケース A: 後方上方 (仰角 60 度) -> 左後方 (仰角 30 度) -> 左前方 45 度への水平旋回
            Func<float, Vector3> a = s =>
            {
                Vector3 d;
                if (s < 0.3f) { float u = s / 0.3f; d = Dir(180f - 40f * u + 0.01f, 60f - 30f * u); }
                else { float w = (s - 0.3f) / 0.7f; d = Dir(140f - 185f * w, 30f); }
                return new Vector3(-d.X, d.Y, d.Z);
            };
            // ケース B: 真後ろ上方 (仰角 65 度) 付近での左右 ±3 度振動
            Func<float, Vector3> b = s => Dir(180f + 3f * (float)Math.Sin(s * 40f), 65f);
            // ケース C: 後方上方から左横 (仰角 30 度) へ移動し、z = 0 境界をまたいで前後 ±10 度往復
            Func<float, Vector3> c = s =>
            {
                if (s < 0.2f) { float u = s / 0.2f; return Dir(-(180f - 90f * u) - 0.01f, 60f - 30f * u); }
                return Dir(-90f + 10f * (float)Math.Sin((s - 0.2f) * 20f), 30f);
            };
            // ケース D: 初期向きから約 110 度・天頂寄りの方向で ±3 度振動
            Func<float, Vector3> d = s => Dir(180f + 3f * (float)Math.Sin(s * 30f), 70f + 3f * (float)Math.Cos(s * 23f));
            // ケース E: 前方 40 度以内での通常の低速左右移動
            Func<float, Vector3> e = s => Dir(-30f + 60f * s, 10f);
            (string name, Func<float, Vector3> path, float dur)[] cases =
            {
                ("背中の上→左横→左前", a, 8f), ("真後ろ上 仰角65 で ±3度", b, 8f), ("背中の上→左横で前後に ±10度", c, 10f),
                ("真後ろ寄りの真上 ±3度", d, 8f), ("前の相手を左右へ", e, 6f),
            };
            string[] names = { "直す前", "頭越しの案", "軸と角度" };
            foreach (var cs in cases)
            {
                var res = new Result[3];
                for (int m = 0; m < 3; m++) res[m] = Run(cs.path, cs.dur, m);
                var line = new StringBuilder();
                for (int m = 0; m < 3; m++)
                    line.Append($" [{names[m]}] ずれ最大 {res[m].maxErr:F0}度・速さ最大 {res[m].maxSpeed:F0}度/秒・ロールの速さ最大 {res[m].maxRollSpeed:F0}度/秒・20度超え {res[m].big}回・終わりの幅 {res[m].endSpread:F1}度;");
                // 判定基準: 軸角方式 (Axis) で初期追従後の 20 度超誤差が 0 回、角速度およびロール角速度が 300 度/秒以下、終盤の振れ幅が 3 度以下
                var ax = res[Axis];
                bool ok = ax.big == 0 && ax.maxSpeed <= 300f && ax.maxRollSpeed <= 300f && ax.endSpread <= 3f;
                if (!ok) fails++;
                sb.AppendLine($"{cs.name}:{line} {(ok ? "OK" : "NG")}");
            }

            // 参考計測: 照準角 60 度範囲内における従来 Euler 方式と軸角方式 (AxisTurn) の比較。
            // 両方式で射出口の前方ベクトルは一致し (誤差 < 0.05 度)、斜め方向でのロール角 (ねじれ) の差のみを計測する。
            {
                float maxDirDiff = 0f, maxRoll = 0f;
                for (float y = -60f; y <= 60f; y += 5f)
                    for (float p = -60f; p <= 60f; p += 5f)
                    {
                        Vector3 v = Wish(Dir(y, p), 60f);
                        // 従来の Euler 方式
                        float ey = (float)Math.Atan2(v.X, v.Z) / Deg, ep = (float)Math.Atan2(v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z)) / Deg;
                        var qe = EulerU(-ep, ey, 0);
                        // 軸角方式
                        float rho = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
                        float ay = 0f, ap = 0f;
                        if (rho > 1e-6f) { float th = (float)Math.Atan2(rho, v.Z) / Deg; ay = th * v.X / rho; ap = th * v.Y / rho; }
                        var qa = AxisTurn(ay, ap);
                        maxDirDiff = Math.Max(maxDirDiff, UAngle(Vector3.Transform(Vector3.UnitZ, qe), Vector3.Transform(Vector3.UnitZ, qa)));
                        maxRoll = Math.Max(maxRoll, UAngle(Vector3.Transform(Vector3.UnitY, qe), Vector3.Transform(Vector3.UnitY, qa)));
                    }
                bool ok = maxDirDiff < 0.05f;
                if (!ok) fails++;
                sb.AppendLine($"参考(球を軸と角度にした場合): 射出口の向きの差 最大 {maxDirDiff:F3}度、ねじれの差 最大 {maxRoll:F1}度(球は今までの式なので、実際には変わらない) {(ok ? "OK" : "NG")}");
            }
            // 射出口ローカル右軸 (+X) の向き検証: 初期向きの後方上下を狙った場合でも、射出口の右軸が基準右軸と反転しないことを確認する。
            {
                int flipped = 0, flippedBefore = 0, total = 0;
                for (float yaw = -180f; yaw <= 180f; yaw += 10f)
                    for (float elev = -80f; elev <= 80f; elev += 10f)
                    {
                        Vector3 v = Wish(Dir(yaw, elev), 120f);
                        // 初期向きの後方上下象限 (z < 0 かつ |y| > |x|。Euler 方式で天頂反転が起きる領域) のみを抽出する。
                        // 側方寄りは基準右軸と目標方向がほぼ平行となり符号比較が不安定なため除外し、連続的なロール速度は上の動的ケースで評価する。
                        if (v.Z >= 0f || Math.Abs(v.Y) <= Math.Abs(v.X)) continue;
                        total++;
                        float rho = (float)Math.Sqrt(v.X * v.X + v.Y * v.Y);
                        float th = (float)Math.Atan2(rho, v.Z) / Deg;
                        var qa = AxisTurn(th * v.X / rho, th * v.Y / rho);
                        // 射出口の右軸を、目標方向に直交する平面へ射影した基準右軸と比較する
                        Vector3 right = Vector3.Transform(Vector3.UnitX, qa);
                        Vector3 restRight = Vector3.Normalize(Vector3.UnitX - Vector3.Dot(Vector3.UnitX, v) * v);
                        if (restRight.LengthSquared() > 0.01f && Vector3.Dot(right, restRight) < 0f) flipped++;
                        float ey = (float)Math.Atan2(v.X, v.Z) / Deg, ep = (float)Math.Atan2(v.Y, Math.Sqrt(v.X * v.X + v.Z * v.Z)) / Deg;
                        Vector3 rightBefore = Vector3.Transform(Vector3.UnitX, EulerU(-ep, ey, 0));
                        if (restRight.LengthSquared() > 0.01f && Vector3.Dot(rightBefore, restRight) < 0f) flippedBefore++;
                    }
                bool ok = flipped == 0;
                if (!ok) fails++;
                sb.AppendLine($"休みの後ろ側を狙う時の射出口の右(扇の左右): 軸と角度で逆になる向き {flipped}/{total}(参考: 左右・上下では {flippedBefore}) {(ok ? "OK" : "NG")}");
            }
            sb.AppendLine(fails == 0 ? "全部 OK" : $"NG {fails} 件");
            return sb.ToString();
        }
    }
}
