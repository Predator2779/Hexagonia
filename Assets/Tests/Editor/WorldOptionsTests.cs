using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет границы настроек мира, которые вводит игрок.</summary>
    public sealed class WorldOptionsTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        // Тип находится в Assembly-CSharp, которая недоступна через ссылку asmdef тестов.
        private static readonly Type Options = Type.GetType("Hexagonia.Expedition.RunArchive+WorldOptions, Assembly-CSharp", true);
        private static FieldInfo[] Settings => Options.GetFields(BindingFlags.Instance | BindingFlags.Public);

        private static object Normalized(object options) => Options.GetMethod("Normalized", Members).Invoke(options, null);
        private static object Defaults() => Options.GetMethod("Defaults", Members).Invoke(null, null);

        [Test]
        public void DefaultsFitTheirRanges()
        {
            object options = Defaults(), normalized = Normalized(options);
            foreach (var field in Settings) Assert.AreEqual(field.GetValue(options), field.GetValue(normalized), field.Name);
        }

        [TestCase(1000000)]
        [TestCase(-1000000)]
        public void ExtremeInputIsClampedOnce(int value)
        {
            object options = Defaults();
            foreach (var field in Settings.Where(field => field.Name != "generationVersion"))
                field.SetValue(options, Convert.ChangeType(value, field.FieldType));

            object normalized = Normalized(options), again = Normalized(normalized);

            foreach (var field in Settings) Assert.AreEqual(field.GetValue(normalized), field.GetValue(again), field.Name);
            foreach (string name in new[] { "radius", "averageDiameter", "sizeSpread", "density", "clusterFrequency", "clusterDensity",
                "oreVariety", "oreFill", "debrisPercent", "tunnelPercent", "fastBodies", "fastSpeed", "driftSpeed", "spinSpeed" })
                Assert.AreNotEqual((float)value, Convert.ToSingle(Options.GetField(name).GetValue(normalized)), name);
        }

        /// <summary>Номер тела в районе занимает 10 бит, поэтому предельные настройки не должны давать больше тел.</summary>
        [Test]
        public void MaximumDensityKeepsBodyNumbersUnique()
        {
            var fieldType = Type.GetType("Hexagonia.Expedition.OreField, Assembly-CSharp", true);
            float Constant(string name) => (float)fieldType.GetField(name, Members).GetRawConstantValue();
            float density = Maximum("DensityRange"), clusters = Maximum("ClusterDensityRange") / 100f;
            for (float diameter = 1; diameter <= Maximum("DiameterRange"); diameter++)
            {
                float region = Math.Max(Constant("RegionTargetSize"), diameter * 2.85f + 4f);
                float area = diameter > Constant("StandardDiameterLimit") ? Math.Max(10000f, diameter * diameter * 3f) : 10000f;
                double bodies = density * region * region / area * (1 + Math.PI * 0.32 * 0.32 * clusters) + 2;
                Assert.Less(bodies, 1024, "диаметр " + diameter);
            }

            float Maximum(string name)
            {
                object range = Options.GetField(name, Members).GetValue(null);
                return (float)range.GetType().GetField("Item2").GetValue(range);
            }
        }
    }
}
