using System.Numerics;
using System.Reflection;
using NUnit.Framework;
using SWLOR.Game.Server.Feature.AppearanceDefinition.ItemAppearance;
using SWLOR.Game.Server.Feature.AppearanceDefinition.TintMap;
using SWLOR.NWN.API.NWScript.Enum.Item;
using AppearanceType = SWLOR.NWN.API.NWScript.Enum.AppearanceType;

namespace SWLOR.Game.Server.Tests.Feature;

public class ShoulderAdjustmentTests
{
    private const BindingFlags Internal = BindingFlags.NonPublic | BindingFlags.Static;
    private static T Method<T>(string name) where T : Delegate =>
        typeof(ShoulderAdjustments).GetMethod(name, Internal)!.CreateDelegate<T>();

    private static readonly Func<ShoulderFit, string> Encode = Method<Func<ShoulderFit, string>>("Encode");
    private static readonly Func<string, ShoulderFit> Decode = Method<Func<string, ShoulderFit>>("Decode");
    private static readonly Type Pivot = typeof(ShoulderFit).Assembly.GetType(typeof(ShoulderFit).Namespace + ".ShoulderPivot", true)!;
    private static readonly Func<string, ShoulderFit, Vector3> Translate =
        Pivot.GetMethod("ShaderTranslation", Internal)!.CreateDelegate<Func<string, ShoulderFit, Vector3>>();

    private static readonly ShoulderFit Sample = new(1.2f, .03f, -.04f, .05f, 15, 30, 350, .9f, .8f, 1.04f);

    [Test]
    public void EachAxisAcceptsPreciseInputAndIndependentSmallAndLargeSteps()
    {
        var step = Method<Func<ShoulderFit, int, int, bool, ShoulderFit>>("AdjustSetting");
        var set = Method<Func<ShoulderFit, int, float, ShoulderFit>>("SetAdjustment");
        var neutral = ShoulderFit.Neutral;
        Assert.That(neutral.Values(), Is.EqualTo(new float[] { 1, 0, 0, 0, 0, 0, 0, 1, 1, 1 }));
        for (var axis = 0; axis < 10; axis++)
        {
            foreach (var direction in new[] { -1, 1 })
            foreach (var coarse in new[] { false, true })
            {
                var expected = neutral.Values();
                var degrees = axis is >= 4 and <= 6;
                expected[axis] += direction * (degrees ? (coarse ? 10f : 1f) : (coarse ? .1f : .01f));
                if (degrees && direction < 0)
                    expected[axis] += 360;
                Assert.That(step(neutral, axis, direction, coarse).Values(), Is.EqualTo(expected));
            }

            var typed = neutral.Values();
            typed[axis] += .001f;
            var fit = set(neutral, axis, typed[axis]);
            Assert.That(Decode(Encode(fit)).Values(), Is.EqualTo(typed));
            Assert.That(set(Sample, axis, float.NaN), Is.EqualTo(Sample));
            Assert.That(set(Sample, axis, float.PositiveInfinity), Is.EqualTo(Sample));
        }
        Assert.That(step(Sample, 0, 0, true), Is.EqualTo(Sample));
        Assert.That(set(Sample, 10, 5), Is.EqualTo(Sample));
    }

    [Test, SetCulture("fr-FR")]
    public void SavedFitsUseInvariantDecimalsAndMirrorAcrossTheWearer()
    {
        var mirror = Method<Func<ShoulderFit, ShoulderFit>>("Reflected");
        Assert.That(Encode(Sample), Is.EqualTo("1.2,0.03,-0.04,0.05,15,30,350,0.9,0.8,1.04"));
        Assert.That(Decode(Encode(Sample)), Is.EqualTo(Sample));
        Assert.That(mirror(Sample), Is.EqualTo(Sample with { X = -.03f, Roll = 330, Yaw = 10 }));
        Assert.That(mirror(mirror(Sample)), Is.EqualTo(Sample));
        Assert.That(Encode(ShoulderFit.Neutral), Is.Empty);
    }

    [TestCase("")]
    [TestCase("incomplete")]
    [TestCase("0,1,1,1,0,0,0,NaN,1,1")]
    [TestCase("1,1,1,1,0,0,0,1,Infinity,1")]
    public void MalformedAndMissingFitsAreNeutral(string text) =>
        Assert.That(Decode(text), Is.EqualTo(ShoulderFit.Neutral));

    [Test]
    public void SavedValuesClampScaleAndTranslationAndWrapAngles() =>
        Assert.That(Decode("0,-100,99,0,361,-90,360,-2,20,1"),
            Is.EqualTo(new ShoulderFit(.1f, -5, 5, 0, 1, 270, 0, .1f, 5, 1)));

    [Test]
    public void OutfitReplacesBothSidesIncludingInactiveStylesAndClearsMissingFits()
    {
        var replace = Method<Action<Func<string, string>, Action<string, string>>>("ReplaceSavedFits");
        var keys = (from side in "LR"
                    from style in new GeneralArmorAppearanceDefinition().Shoulder
                    where style > 2
                    select $"SW_SHO_{side}_{style:D3}").ToArray();
        Assert.That(keys, Has.Length.EqualTo(112));
        var armor = new Dictionary<string, string> { ["unrelated"] = "keep" };
        var outfit = keys.ToDictionary(key => key, _ => Encode(Sample));
        void Copy() => replace(key => outfit.GetValueOrDefault(key, ""), (key, value) =>
        {
            if (string.IsNullOrEmpty(value))
                armor.Remove(key);
            else
                armor[key] = value;
        });

        Copy();
        Assert.That(keys.All(key => armor[key] == Encode(Sample)), Is.True);
        outfit.Clear();
        outfit["SW_SHO_R_003"] = "2.5,0,0.4,0.4,0,0,0,1,1,1";
        outfit["SW_SHO_L_006"] = Encode(Sample);
        outfit["SW_SHO_R_261"] = Encode(Sample with { Yaw = 10 });
        Copy();
        Assert.That(armor, Has.Count.EqualTo(4));
        Assert.That(outfit.All(pair => armor[pair.Key] == pair.Value), Is.True);
        outfit.Clear();
        Copy();
        Assert.That(armor.Keys, Is.EquivalentTo(new[] { "unrelated" }));
        Assert.That(armor["unrelated"], Is.EqualTo("keep"));
    }

    [Test]
    public void LargeBodiesStayExcludedThroughActiveAndReservedRobePhenotypes()
    {
        var supported = Method<Func<int, bool>>("SupportsBasePhenotype");
        var robes = new RobeModelCatalog(new[] { ("normal", 34, 0), ("large", 35, 2) },
            new[] { (36, 0), (37, 2), (219, 0) });
        foreach (var body in new[] { 0, 1, 2, 34, 35, 36, 37, 219 })
            Assert.That(supported(robes.GetBasePhenotype(body)), Is.EqualTo(body is not (2 or 35 or 37)), $"Body {body}");
    }

    [Test]
    public void OnlyCataloguedShoulderStylesCanBeAdjusted()
    {
        var allowed = Method<Func<AppearanceType, AppearanceArmor, int, bool>>("IsAdjustable");
        foreach (var (species, definition) in ArmorAppearanceCatalog.Definitions)
        {
            foreach (var side in new[] { AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder })
            {
                var styles = Enumerable.Range(-1, 264).Append(1000).Where(id => allowed(species, side, id));
                Assert.That(styles, Is.EquivalentTo(definition.Shoulder.Where(id => id > 2)), $"{species} {side}");
            }
            Assert.That(allowed(species, AppearanceArmor.Torso, 3), Is.False);
        }
    }

    [Test]
    public void EveryPlayableBodyUsesItsOwnSourceCenterEvenUnderARobe()
    {
        var centers = (IReadOnlyDictionary<string, Vector3>)Pivot.GetField("Centers", Internal)!.GetValue(null)!;
        var expected = new HashSet<string>();
        var styles = new GeneralArmorAppearanceDefinition().Shoulder.Where(style => style > 2).ToArray();
        foreach (var gender in "fm")
        foreach (var race in "hdeo")
        foreach (var side in new[] { AppearanceArmor.LeftShoulder, AppearanceArmor.RightShoulder })
        foreach (var style in styles)
        {
            var family = $"p{gender}{race}";
            var key = $"{family}0_sho{(side == AppearanceArmor.LeftShoulder ? 'l' : 'r')}{style:D3}";
            var resolved = ArmorPartAppearance.ResolveModel(family + "219", side, style, _ => 0, centers.ContainsKey);
            Assert.That(resolved, Is.EqualTo(key));
            expected.Add(key);
        }
        Assert.That(centers.Keys, Is.EquivalentTo(expected));
    }

    [TestCase("PMH0_SHOL058", .203070004f, .023355003f, .242694996f)]
    [TestCase("pmh0_shor058", -.203070004f, .023355003f, .242694996f)]
    [TestCase("pmh0_shol100", .203070004f, .041819997f, .242694996f)]
    [TestCase("pmh0_shor100", -.203070004f, .041819997f, .242694996f)]
    [TestCase("pmo0_shol102", -.057093494f, .061870992f, .019823514f)]
    [TestCase("pmh0_shol258", -.030974999f, .095489999f, -.573910013f)]
    [TestCase("pmh0_shor258", -.015989998f, .146315005f, -.576979980f)]
    [TestCase("pfo0_shol260", .264740005f, -.159045011f, -.807770014f)]
    public void CenterStaysFixedUnderCombinedScaleAndRotation(string model, float x, float y, float z)
    {
        var fit = Sample with { Pitch = 90, Roll = 90, Yaw = 90 };
        var move = new Vector3(fit.X, fit.Y, fit.Z);
        var center = new Vector3(x, y, z);
        // Three positive quarter turns in XYZ order map (x, y, z) to (z, y, -x).
        var rotated = new Vector3(z * fit.ScaleZ, y * fit.ScaleY, -x * fit.ScaleX) * fit.Scale;
        var adjusted = rotated + Translate(model, fit);
        Assert.That(Vector3.Distance(adjusted, center + move), Is.LessThan(.000001f));
        Assert.That(Translate(model, ShoulderFit.Neutral with { X = fit.X, Y = fit.Y, Z = fit.Z }), Is.EqualTo(move));
    }
}
