using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NWN.Native.API;
using SWLOR.Game.Server.Domain.Foundation;
using SWLOR.Game.Server.Entity;
using SWLOR.Game.Server.Extension;
using SWLOR.Game.Server.Native;
using SWLOR.Game.Server.Core;

namespace SWLOR.Game.Server.Domain.Foundation;

/// <summary>
/// Runs the character migrations over every saved character in the server vault at boot, before players can
/// connect, so characters whose players have not logged in since a release are upgraded too. Files are read,
/// converted and written on worker threads; records are loaded and saved on the main thread.
/// </summary>
internal static class CharacterFileUpgrade
{
    /// <summary>Files without the checkpoint predate it; their record version stands in, up to this version.</summary>
    private const int LastPlayerVersionWithoutFileCheckpoint = 12;

    /// <summary>
    /// The oldest character this build upgrades. Player migrations up to this version ran on every production character
    /// and are deleted, so a file or record below it (including a file without a checkpoint) is refused and kept as
    /// saved instead of being marked current without them. Upgrade such a character with an older build first.
    /// </summary>
    internal const int OldestUpgradableVersion = 27;

    /// <summary>
    /// Finds and creates every character migration, in version order. The migration service loads them once and keeps
    /// the list; callers without a service (the tests of single migrations) read <see cref="Migrations"/>, which loads them again.
    /// </summary>
    internal static ICharacterMigration[] LoadMigrations() => typeof(ICharacterMigration).Assembly.GetTypes()
        .Where(type => !type.IsAbstract && !type.IsInterface && typeof(ICharacterMigration).IsAssignableFrom(type))
        .Select(type => (ICharacterMigration)Activator.CreateInstance(type))
        .OrderBy(migration => migration.Version)
        .ToArray();

    internal static IReadOnlyList<ICharacterMigration> Migrations => LoadMigrations();

    internal static int LatestVersion => LatestVersionOf(Migrations);

    /// <summary>
    /// The version an upgraded or new character holds: the newest of the migrations, and never below
    /// <see cref="OldestUpgradableVersion"/>, so retiring every migration still refuses older characters.
    /// </summary>
    internal static int LatestVersionOf(IReadOnlyList<ICharacterMigration> migrations) =>
        LatestOf(migrations.Select(migration => migration.Version));

    internal static int LatestOf(IEnumerable<int> versions) => versions.Append(OldestUpgradableVersion).Max();

    /// <summary>The checkpoint saved in a character file: its root PlayerFileVer field.</summary>
    internal static int ReadFileVersion(SavedCharacter character) => character.ReadInteger(PlayerFileFieldNames.FileVersion);

    /// <summary>
    /// The version a character file has reached: its checkpoint, or for a file without one, its record's
    /// version up to the last version that predates checkpoints.
    /// </summary>
    internal static int ResolveFileVersion(int checkpoint, int recordVersion) =>
        checkpoint != 0 ? checkpoint : Math.Min(recordVersion, LastPlayerVersionWithoutFileCheckpoint);

    /// <summary>
    /// True when a character is older than this build can upgrade: its file (by its checkpoint, see
    /// <see cref="ResolveFileVersion"/>) or its record is below <see cref="OldestUpgradableVersion"/>.
    /// </summary>
    internal static bool IsBelowOldestUpgradableVersion(int fileVersion, int recordVersion) =>
        fileVersion < OldestUpgradableVersion || recordVersion < OldestUpgradableVersion;

    /// <summary>True when a character file (by its checkpoint) and its record have both reached the latest version.</summary>
    internal static bool IsCurrent(int checkpoint, Player record) => IsCurrentAt(checkpoint, record, LatestVersion);

    /// <summary><see cref="IsCurrent"/> against a latest version the caller already knows.</summary>
    internal static bool IsCurrentAt(int checkpoint, Player record, int latestVersion) =>
        record.Version >= latestVersion && ResolveFileVersion(checkpoint, record.Version) >= latestVersion;

    /// <summary>
    /// Applies every migration the file or the record is behind on. The file and the record keep their own
    /// checkpoints, as at login: a migration changes the file when the file is behind it and the record when
    /// the record is. Returns null when the character is current.
    /// </summary>
    /// <param name="recordVersionBeforeUpgrade">
    /// The record's version before this boot upgraded another file that shares it; a file without a checkpoint is
    /// judged by it rather than by the record the other file already advanced.
    /// </param>
    internal static CharacterUpgradeResult Upgrade(ISavedCharacterDataService characterData, byte[] file, Player record, Beast activeBeast = null, int? recordVersionBeforeUpgrade = null) =>
        UpgradeWith(characterData, Migrations, file, record, activeBeast, recordVersionBeforeUpgrade);

    /// <summary><see cref="Upgrade"/> with the migrations the caller already loaded.</summary>
    internal static CharacterUpgradeResult UpgradeWith(ISavedCharacterDataService characterData, IReadOnlyList<ICharacterMigration> migrations, byte[] file, Player record,
        Beast activeBeast = null, int? recordVersionBeforeUpgrade = null)
    {
        var latestVersion = LatestVersionOf(migrations);
        var character = new SavedCharacter(characterData, file, record) { ActiveBeast = activeBeast };
        var recordVersion = recordVersionBeforeUpgrade ?? record.Version;
        var fileVersion = ResolveFileVersion(ReadFileVersion(character), recordVersion);
        var start = Math.Min(record.Version, fileVersion);
        if (start >= latestVersion)
            return null;
        if (IsBelowOldestUpgradableVersion(fileVersion, recordVersion))
            throw new UnsupportedCharacterVersionException(
                $"The character file is at version {fileVersion} and its record at {recordVersion}; this build upgrades characters from version {OldestUpgradableVersion}. Upgrade it with an older build first.");
        // A record that reached a version received that migration's record changes with the file it was saved with
        // (at login before this upgrade existed), so an older file restored beside it changes only the file.
        var recordEffectsThrough = Math.Max(record.CharacterFileVersion, recordVersion);

        foreach (var migration in migrations.Where(migration => migration.Version > start))
        {
            if (fileVersion < migration.Version)
            {
                character.AppliesRecordEffects = recordEffectsThrough < migration.Version;
                migration.Migrate(character);
                fileVersion = migration.Version;
            }
            if (record.Version < migration.Version)
            {
                migration.MigratePlayerData(record);
                record.Version = migration.Version;
            }
        }

        // A migration that changes an item's base item can leave it overlapping another item or past its grid.
        character.RepairPlacement();
        character.WriteInteger(PlayerFileFieldNames.FileVersion, fileVersion);
        record.CharacterFileVersion = Math.Max(record.CharacterFileVersion, fileVersion);
        record.UpgradeNotices ??= new List<string>();
        // A retry after a crash repeats file migrations, and their notices with them.
        foreach (var notice in character.Notices.Where(notice => !record.UpgradeNotices.Contains(notice)))
            record.UpgradeNotices.Add(notice);
        return new CharacterUpgradeResult(character.Serialize(), record, character.Overflow, start);
    }

    /// <summary>
    /// Makes the next boot read the whole vault again, for a character file that was restored or imported after the
    /// vault was last marked current.
    /// </summary>
    internal static void RequestVaultRescan(IDBService db)
    {
        var config = db.Get<ServerConfiguration>("SWLOR_CONFIG");
        if (config == null || config.CharacterFileVersion == 0)
            return;
        config.CharacterFileVersion = 0;
        db.Set(config);
    }

    /// <summary>
    /// Upgrades every character file in the server vault. Returns false when any character could not be
    /// upgraded; those keep their saved state and are tried again at the next boot.
    /// </summary>
    internal static bool UpgradeServerVault(IDBService db, IReadOnlyList<ICharacterMigration> migrations, ISavedCharacterDataService characterData)
    {
        var latestVersion = LatestVersionOf(migrations);
        var config = db.Get<ServerConfiguration>("SWLOR_CONFIG");
        if (config != null && config.CharacterFileVersion >= latestVersion)
            return true;

        var vault = GetServerVaultDirectory();
        if (!Directory.Exists(vault))
        {
            Log.Write(LogGroup.Migration, $"Character upgrade: no server vault at '{vault}'.", true);
            return true;
        }

        var stopwatch = Stopwatch.StartNew();
        characterData.Load();
        var files = ServerVaultFile.EnumerateFiles(vault, ".bic").ToArray();
        Log.Write(LogGroup.Migration, $"Character upgrade to version {latestVersion}: checking {files.Length} character files in '{vault}'.", true);

        // The server image links its run folder's servervault to the mounted home; keep backups beside the real folder.
        var vaultRoot = Path.TrimEndingDirectorySeparator(vault);
        var realVault = new DirectoryInfo(vaultRoot).ResolveLinkTarget(true)?.FullName ?? vaultRoot;
        var backupDirectory = Path.Combine(Path.GetDirectoryName(realVault) ?? realVault,
            "servervault_backups", $"character-upgrade-{latestVersion}-{DateTime.UtcNow:yyyyMMddHHmmss}");
        var counts = new UpgradeCounts();
        var recordVersions = new Dictionary<string, int>();
        // Files that share a record wait for a later round, so each converts from the record the previous one saved.
        var queue = files;
        while (queue.Length > 0)
        {
            var seen = new HashSet<string>();
            var deferred = new List<string>();
            foreach (var batch in queue.Chunk(BatchSize))
            {
                UpgradeBatch(db, characterData, migrations, batch, vault, backupDirectory, seen, deferred, counts, recordVersions);
                Log.Write(LogGroup.Migration, $"Character upgrade: {counts.Done}/{files.Length} files ({counts.Upgraded} upgraded, " +
                    $"{counts.Current} current, {counts.Skipped} without an initialized record, {counts.Refused} too old, {counts.Failed} failed) in {stopwatch.Elapsed:hh\\:mm\\:ss}.", true);
            }
            queue = deferred.ToArray();
        }

        Log.Write(LogGroup.Migration, $"Character upgrade to version {latestVersion} finished in {stopwatch.ElapsedMilliseconds}ms: " +
            $"{counts.Upgraded} upgraded, {counts.Current} current, {counts.Skipped} without an initialized record, {counts.Refused} too old, {counts.Failed} failed, " +
            $"{counts.Overflowed} items moved to overflow storage.", true);
        // A character too old for this build stays refused at every boot, so it does not keep the vault on the retry
        // path; only failures a later boot can fix do.
        if (counts.Failed > 0)
            return false;

        config ??= new ServerConfiguration();
        config.CharacterFileVersion = latestVersion;
        db.Set(config);
        return true;
    }

    private const int BatchSize = 500;

    private static void UpgradeBatch(IDBService db, ISavedCharacterDataService characterData, IReadOnlyList<ICharacterMigration> migrations, string[] batch, string vault, string backupDirectory, HashSet<string> seen,
        List<string> deferred, UpgradeCounts counts, Dictionary<string, int> recordVersions)
    {
        var pending = new CharacterFile[batch.Length];
        Parallel.For(0, batch.Length, index => pending[index] = CharacterFile.Read(characterData, batch[index]));

        // DB is not thread-safe: load records here and give each conversion its own copy.
        foreach (var character in pending)
        {
            if (character.Error != null || character.IsDM || string.IsNullOrEmpty(character.Id))
                continue;
            if (!seen.Add(character.Id))
            {
                character.Deferred = true;
                deferred.Add(character.Path);
                continue;
            }
            var record = db.Get<Player>(character.Id);
            try
            {
                // A resumed file may still be behind a newer release; it is upgraded like any other below.
                if (character.ResumeOrDiscardPendingFile(record))
                    Log.Write(LogGroup.Migration, $"Character upgrade finished an interrupted save for '{ServerVaultFile.DisplayPath(character.Path)}' [{character.Id}].", true);
            }
            catch (Exception ex)
            {
                // Only this character waits for the next boot; the rest of the vault is still upgraded.
                character.Fail(ex);
                continue;
            }
            // Characters still being created are set up at login (PlayerInitialization), not upgraded.
            if (record == null || record.IsDeleted || record.Version == 0 || record.CharacterInitializationPending)
                continue;
            character.Record = JsonConvert.DeserializeObject<Player>(JsonConvert.SerializeObject(record));
            // Files that share a record are judged by its version before the first of them advanced it.
            if (!recordVersions.TryGetValue(character.Id, out var versionBeforeUpgrade))
                recordVersions[character.Id] = versionBeforeUpgrade = record.Version;
            character.RecordVersionBeforeUpgrade = versionBeforeUpgrade;
            if (!string.IsNullOrWhiteSpace(record.ActiveBeastId))
                character.ActiveBeast = db.Get<Beast>(record.ActiveBeastId);
        }

        Parallel.For(0, pending.Length, index => pending[index].Convert(characterData, migrations));

        foreach (var character in pending)
        {
            if (character.Deferred)
                continue;
            if (character.Unsupported != null)
            {
                counts.Refused++;
                Log.Write(LogGroup.Migration, $"Character upgrade refused '{ServerVaultFile.DisplayPath(character.Path)}' [{character.Id}]: " +
                    $"{character.Unsupported} The file is kept as saved; an administrator must upgrade it with an older build.", true);
                continue;
            }
            if (character.Error != null)
            {
                counts.Failed++;
                Log.Write(LogGroup.Migration, $"Character upgrade failed for '{ServerVaultFile.DisplayPath(character.Path)}' [{character.Id}]: {character.Error}", true);
                continue;
            }
            if (character.Record == null)
            {
                counts.Skipped++;
                continue;
            }
            if (character.Result == null)
            {
                counts.Current++;
                continue;
            }
            try
            {
                Commit(db, character, vault, backupDirectory);
                counts.Upgraded++;
                counts.Overflowed += character.Result.Overflow.Count;
            }
            catch (Exception ex)
            {
                counts.Failed++;
                Log.Write(LogGroup.Migration, $"Character upgrade could not save '{ServerVaultFile.DisplayPath(character.Path)}' [{character.Id}]: {ex.ToMessageAndCompleteStacktrace()}", true);
            }
        }
    }

    private sealed class UpgradeCounts
    {
        public int Upgraded { get; set; }
        public int Current { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public int Refused { get; set; }
        public int Overflowed { get; set; }
        public int Done => Upgraded + Current + Skipped + Refused + Failed;
    }

    /// <summary>
    /// Writes the upgraded file beside the original and keeps the original as a backup before saving the record, then
    /// moves the upgraded file into place. A crash after the record is saved leaves that file behind, and the next boot
    /// finishes the move (<see cref="CharacterFile.ResumeOrDiscardPendingFile"/>); a crash before it leaves the record
    /// unchanged and the file is upgraded again. Overflow items use identities derived from the file, its contents and
    /// the upgrade, so a retry replaces them instead of adding copies, and a save that fails before the record is
    /// written removes the upgraded file and its overflow items together, without touching items an earlier upgrade of
    /// another file at that path stored.
    /// </summary>
    private static void Commit(IDBService db, CharacterFile character, string vault, string backupDirectory)
    {
        var result = character.Result;
        var pending = CharacterFile.PendingPath(character.Path);
        var stored = new List<string>();
        var contentKey = result.Overflow.Count > 0 ? character.ContentKey : string.Empty;
        try
        {
            for (var index = 0; index < result.Overflow.Count; index++)
            {
                var item = result.Overflow[index];
                var id = $"{character.Id}-{character.FileKey}-{contentKey}-{result.FromVersion}-{index}";
                db.Set(new OverflowItem
                {
                    Id = id,
                    PlayerId = character.Id,
                    Name = item.Name,
                    Resref = item.Resref,
                    Tag = item.Tag,
                    Quantity = item.Quantity,
                    Data = item.Data,
                });
                stored.Add(id);
            }
            ServerVaultFile.WriteAllBytes(pending, result.File);
            var backup = Path.Combine(backupDirectory, Path.GetRelativePath(vault, character.Path));
            ServerVaultFile.CreateDirectory(Path.GetDirectoryName(backup)!);
            if (!ServerVaultFile.Exists(backup))
                ServerVaultFile.Copy(character.Path, backup);
            db.Set(result.Record);
        }
        catch
        {
            // Until the record holds the upgrade, the original file still has these items; a claim must not copy them.
            // The upgraded file goes with its overflow items: if another file sharing the record advanced it, a later
            // boot would install a leftover upgraded file without them.
            if (DiscardPendingFile(character, pending))
                foreach (var id in stored)
                    db.Delete<OverflowItem>(id);
            throw;
        }
        ServerVaultFile.Move(pending, character.Path);
    }

    /// <summary>
    /// Deletes an upgraded file a failed save left beside the original. False when it cannot be deleted; its overflow
    /// items then stay with it, since a later boot may still install it.
    /// </summary>
    private static bool DiscardPendingFile(CharacterFile character, string pending)
    {
        try
        {
            if (ServerVaultFile.Exists(pending))
                ServerVaultFile.Delete(pending);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write(LogGroup.Migration, $"Character upgrade could not remove '{ServerVaultFile.DisplayPath(pending)}' [{character.Id}] after a failed save; " +
                $"its overflow items are kept with it: {ex.Message}", true);
            return false;
        }
    }

    private static string GetServerVaultDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("SWLOR_SERVERVAULT_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;
        using var alias = new CExoString("SERVERVAULT");
        return NWNXLib.g_pExoBase.m_pcExoAliasList.GetAliasPath(alias).ToString();
    }

    private sealed class CharacterFile
    {
        public string Path { get; private init; }
        public byte[] Data { get; private set; }

        /// <summary>
        /// A stable identity for this file within the vault, so files that share a record keep separate overflow items.
        /// </summary>
        public string FileKey => Fnv1a(ServerVaultFile.EncodePath(
            System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)) + "/" + System.IO.Path.GetFileName(Path).ToLowerInvariant()));

        /// <summary>
        /// The identity of the file being upgraded. A retry of the same upgrade reads the same file and keeps its overflow
        /// ids; a different file later restored at the same path gets new ones, so its upgrade never overwrites or rolls
        /// back the overflow items an earlier upgrade stored.
        /// </summary>
        public string ContentKey => Fnv1a(Data);

        // FNV-1a. A cryptographic hash would load the runtime's OpenSSL bindings into the server process.
        private static string Fnv1a(byte[] bytes)
        {
            var hash = 14695981039346656037UL;
            foreach (var b in bytes)
                hash = (hash ^ b) * 1099511628211UL;
            return hash.ToString("x16");
        }
        public string Id { get; private init; }
        public bool IsDM { get; private init; }
        public Player Record { get; set; }
        public Beast ActiveBeast { get; set; }
        public int RecordVersionBeforeUpgrade { get; set; }
        public bool Deferred { get; set; }
        public CharacterUpgradeResult Result { get; private set; }
        public string Error { get; private set; }
        /// <summary>Why the character is too old for this build, when it is.</summary>
        public string Unsupported { get; private set; }

        /// <summary>The upgraded file written beside a character file until its record is saved.</summary>
        public static string PendingPath(string path) => path + ".upgrade";

        /// <summary>The checkpoint of an upgraded file left by an interrupted save; 0 when none or unreadable.</summary>
        private int PendingVersion { get; init; }

        private bool HasPendingFile { get; init; }

        /// <summary>
        /// Main thread. An upgraded file left beside the character file is moved into place when the record already
        /// holds that upgrade, and deleted otherwise so the file is upgraded again. Returns true when it was moved.
        /// </summary>
        public bool ResumeOrDiscardPendingFile(Player record)
        {
            if (!HasPendingFile)
                return false;
            if (record != null && PendingVersion > 0 && record.CharacterFileVersion >= PendingVersion)
            {
                ServerVaultFile.Move(PendingPath(Path), Path);
                Data = ServerVaultFile.ReadAllBytes(Path);
                return true;
            }
            ServerVaultFile.Delete(PendingPath(Path));
            return false;
        }

        public static CharacterFile Read(ISavedCharacterDataService characterData, string path)
        {
            try
            {
                var data = ServerVaultFile.ReadAllBytes(path);
                var character = new SavedCharacter(characterData, data, null);
                var pending = PendingPath(path);
                var hasPending = ServerVaultFile.Exists(pending);
                var pendingVersion = 0;
                if (hasPending)
                {
                    try { pendingVersion = ReadFileVersion(new SavedCharacter(characterData, ServerVaultFile.ReadAllBytes(pending), null)); }
                    catch (Exception) { pendingVersion = 0; }
                }
                return new CharacterFile
                {
                    Path = path,
                    Data = data,
                    Id = character.Id,
                    IsDM = character.ReadInteger("IsDM") != 0,
                    HasPendingFile = hasPending,
                    PendingVersion = pendingVersion,
                };
            }
            catch (Exception ex)
            {
                return new CharacterFile { Path = path, Error = ex.Message };
            }
        }

        public void Fail(Exception ex) => Error = ex.ToString();

        public void Convert(ISavedCharacterDataService characterData, IReadOnlyList<ICharacterMigration> migrations)
        {
            if (Error != null || Record == null)
                return;
            try
            {
                Result = UpgradeWith(characterData, migrations, Data, Record, ActiveBeast, RecordVersionBeforeUpgrade);
            }
            catch (UnsupportedCharacterVersionException ex)
            {
                Unsupported = ex.Message;
            }
            catch (Exception ex)
            {
                Error = ex.ToString();
            }
        }
    }
}

/// <summary>An upgraded character: its new file, its record, and the items moved to overflow storage.</summary>
internal sealed record CharacterUpgradeResult(byte[] File, Player Record, IReadOnlyList<SavedOverflowItem> Overflow, int FromVersion);
