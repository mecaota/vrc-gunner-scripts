using Mecaota.Gunner.Tests.Models;
using NUnit.Framework;

namespace Mecaota.Gunner.Tests
{
    // 照準・ボーン連動ロジックの Unity 非依存の数理モデル (Models) を検証する EditMode テスト群。
    // 各モデルクラスは GunnerController.cs の計算式に対応しており、Tools~/verify/build.sh からも直接実行される。最終行が「全部 OK」であれば合格。
    public class ModelTests
    {
        static void Pass(string report)
        {
            string[] lines = report.Trim().Split('\n');
            Assert.AreEqual("全部 OK", lines[lines.Length - 1].Trim(), report);
        }

        [Test] public void Chain() => Pass(ChainMathTest.Run());
        [Test] public void EmitterSelect() => Pass(EmitterSelectTest.Run());
        [Test] public void FollowSpeed() => Pass(FollowSpeedTest.Run());
        [Test] public void RealPosition() => Pass(RealPositionTest.Run());
        [Test] public void Swing() => Pass(SwingTest.Run());
        [Test] public void Switch() => Pass(SwitchTest.Run());
    }
}
