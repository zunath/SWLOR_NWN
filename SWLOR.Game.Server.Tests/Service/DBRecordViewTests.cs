using System.Collections;
using System.Reflection;
using FluentAssertions;
using Newtonsoft.Json;
using NUnit.Framework;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Service;
using SWLOR.Game.Server.Service.PerkService;

namespace SWLOR.Game.Server.Tests.Service;

/// <summary>
/// Views kept beside a record's cached JSON. Writes that reach Redis are covered by PlayerDataCacheEngineTests; here a
/// finished write is the cache replacement they share.
/// </summary>
[NonParallelizable]
public class DBRecordViewTests
{
    private const PerkType Perk = PerkType.Tame;
    private string _id;
    private int _builds;

    [SetUp]
    public void SetUp()
    {
        _id = Guid.NewGuid().ToString();
        _builds = 0;
        Field<IDictionary>("_keyPrefixByType")[typeof(Player)] = nameof(Player);
        Field<HashSet<Type>>("_jsonCachedTypes").Add(typeof(Player));
        EndFrame();
        Write(2);
    }

    [TearDown]
    public void TearDown()
    {
        EndFrame();
        Field<IDictionary>("_jsonAcrossFrames").Clear();
        Field<HashSet<Type>>("_jsonCachedTypes").Remove(typeof(Player));
        Field<IDictionary>("_keyPrefixByType").Remove(typeof(Player));
    }

    [Test]
    public void View_IsReusedAcrossFramesWithoutLoadingTheRecord()
    {
        Level().Should().Be(2);
        EndFrame();

        Level().Should().Be(2);
        _builds.Should().Be(1);
        Field<IDictionary>("_cachedEntities").Contains(_id).Should().BeFalse("the kept view answers without the record");
    }

    [Test]
    public void UnsavedChange_IsSeenInItsFrameAndNeverKept()
    {
        Level();
        EndFrame();
        DB.Get<Player>(_id).Perks[Perk] = 5;
        Level().Should().Be(5, "readers share the frame's instance");
        EndFrame();
        Level().Should().Be(2);
    }

    [Test]
    public void UnsavedChange_MadeBeforeTheFirstView_IsNeverKept()
    {
        DB.Get<Player>(_id).Perks[Perk] = 5;
        Level().Should().Be(5);
        EndFrame();
        Level().Should().Be(2);
    }

    [Test]
    public void UnsavedChange_MadeAfterTheViewWasBuilt_DoesNotReachTheKeptView()
    {
        Level();
        DB.Get<Player>(_id).Perks[Perk] = 5;
        EndFrame();
        Level().Should().Be(2);
    }

    [Test]
    public void Write_DiscardsTheKeptView()
    {
        Level();
        EndFrame();
        Write(3);
        Level().Should().Be(3);
        EndFrame();
        Level().Should().Be(3);
    }

    [Test]
    public void ClearingTheFullCache_DiscardsTheKeptView()
    {
        Level();
        EndFrame();
        for (var index = 0; index < 2000; index++)
            Remember(Guid.NewGuid().ToString(), "{}");

        HasSavedRecord().Should().BeFalse("the kept view goes with its record");
    }

    [Test]
    public void EveryWrite_DiscardsTheKeptViewBeforeItReachesTheDatabase([Values("Set", "Delete", "SetUnindexedJsonProperty")] string write)
    {
        Level();
        EndFrame();
        var arguments = write switch
        {
            "Set" => new object[] { new Player(_id) },
            "Delete" => new object[] { _id },
            _ => new object[] { _id, nameof(Player.Perks), "{}" },
        };
        var method = typeof(DB).GetMethod(write, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(Player));

        // There is no database here, so each write fails after dropping what it is about to replace.
        method.Invoking(target => target.Invoke(null, arguments)).Should().Throw<TargetInvocationException>();

        HasSavedRecord().Should().BeFalse();
    }

    [Test]
    public void PerkLevels_AreCopiedFromTheRecord()
    {
        var record = new Player(_id);
        record.Perks[Perk] = 2;
        var type = typeof(DB).Assembly.GetType("SWLOR.Game.Server.Service.PerkService.PlayerPerkLevels", true)!;
        var levels = Activator.CreateInstance(type, record);

        record.Perks[Perk] = 5;

        type.GetMethod("Get")!.Invoke(levels, new object[] { Perk }).Should().Be(2);
    }

    private bool HasSavedRecord() => Field<IDictionary>("_jsonAcrossFrames").Contains($"{nameof(Player)}:{_id}");

    private int Level() => GetView(player =>
    {
        _builds++;
        return player.Perks[Perk].ToString();
    });

    private int GetView(Func<Player, string> build)
    {
        var method = typeof(DB).GetMethod("GetView", BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(Player), typeof(string));
        return int.Parse((string)method.Invoke(null, new object[] { _id, build })!);
    }

    private void Write(int level)
    {
        var record = new Player(_id);
        record.Perks[Perk] = level;
        Remember(_id, JsonConvert.SerializeObject(record));
    }

    private static void Remember(string id, string json) =>
        typeof(DB).GetMethod("RememberJson", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { $"{nameof(Player)}:{id}", json });

    private static void EndFrame() => Field<IDictionary>("_cachedEntities").Clear();

    private static T Field<T>(string name) =>
        (T)typeof(DB).GetField(name, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
}
