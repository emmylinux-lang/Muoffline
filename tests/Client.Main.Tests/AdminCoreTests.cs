using System;
using System.IO;
using System.Linq;
using Client.Main.Core;
using Client.Main.Core.Admin;
using Client.Main.Core.Client;
using Microsoft.Extensions.Logging.Abstractions;
using MUnique.OpenMU.Network.Packets;
using MUnique.OpenMU.Network.Packets.ServerToClient;

internal static class AdminCoreTests
{
    public static void RunAll(Action<string, Action> run, Action<bool, string> assertTrue)
    {
        run("Admin: v1 save migrates cleanly to v2 with default WCoin/Role/Vault", () => TestV1ToV2Migration(assertTrue));
        run("Admin: account role, ban, CtlCode, WCoin, and vault zen", () => TestAccountRoleAndCurrencies(assertTrue));
        run("Admin: character stats, vitals recalc, skills, and live state sync", () => TestCharacterStatsAndSkills(assertTrue));
        run("Admin: inventory, equipped, vault item add/update/repair/remove", () => TestStorageItemCrud(assertTrue));
        run("Admin: item builder presets and backup/restore", () => TestPresetsAndBackupRestore(assertTrue));
        run("Admin: catalog search and localizer overrides", () => TestCatalogAndLocalization(assertTrue));
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "mu_admin_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TestV1ToV2Migration(Action<bool, string> assertTrue)
    {
        string dir = CreateTempDir();
        try
        {
            string savePath = Path.Combine(dir, "legacy_save.json");
            File.WriteAllText(savePath, """
            {
              "version": 1,
              "activeCharacterName": "LegacyDK",
              "character": {
                "name": "LegacyDK",
                "class": "BladeMaster",
                "level": 350,
                "strength": 100,
                "agility": 80,
                "vitality": 60,
                "energy": 40,
                "zen": 50000
              },
              "characters": []
            }
            """);

            using var svc = new OfflineSaveService(savePath, NullLoggerFactory.Instance);
            var loaded = svc.LoadOrCreate();

            assertTrue(loaded.Version == 2, "Save should upgrade to version 2");
            assertTrue(loaded.AccountName == "offline_admin", "Default account name expected");
            assertTrue(loaded.WCoinC == 0 && loaded.WCoinP == 0 && loaded.GoblinPoints == 0, "Default WCoin should be 0");
            assertTrue(loaded.VaultItems != null && loaded.VaultItems.Count == 0, "VaultItems should initialize empty");
            assertTrue(loaded.Character?.Name == "LegacyDK", "Legacy character should be preserved");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void TestAccountRoleAndCurrencies(Action<bool, string> assertTrue)
    {
        string dir = CreateTempDir();
        try
        {
            string savePath = Path.Combine(dir, "save.json");
            using var svc = new OfflineSaveService(savePath, NullLoggerFactory.Instance);
            svc.LoadOrCreate();
            var liveState = new CharacterState(NullLoggerFactory.Instance);
            svc.ApplyToCharacterState(liveState);

            var provider = new OfflineJsonAdminProvider(
                svc,
                liveStateProvider: () => liveState,
                mainThreadDispatcher: a => a());

            var accs = provider.GetAccountsAsync().GetAwaiter().GetResult();
            assertTrue(accs.Count == 1, "Expected 1 offline account");

            var roleRes = provider.UpdateAccountRoleAsync(accs[0].AccountId, new AdminRoleUpdateRequest
            {
                Role = (int)AccountRole.Admin,
                VipLevel = 5,
                IsBanned = false
            }).GetAwaiter().GetResult();
            assertTrue(roleRes.Success, "Role update should succeed");
            assertTrue(svc.Current.AccountRole == (int)AccountRole.Admin, "AccountRole should persist as Admin");
            assertTrue(svc.Current.Character.CtlCode == 32, "Admin role should set CtlCode=32");
            assertTrue(liveState.Status == CharacterStatus.GameMaster, "Live CharacterState status should become GameMaster");

            var banRes = provider.UpdateAccountRoleAsync(accs[0].AccountId, new AdminRoleUpdateRequest
            {
                Role = (int)AccountRole.Normal,
                IsBanned = true,
                BanReason = "Test ban"
            }).GetAwaiter().GetResult();
            assertTrue(banRes.Success && svc.Current.Character.CtlCode == 1, "Ban should set CtlCode=1");
            assertTrue(liveState.Status == CharacterStatus.Banned, "Live CharacterState status should become Banned");

            var coinRes = provider.AdjustCurrenciesAsync(accs[0].AccountId, new AdminCurrencyAdjustRequest
            {
                DeltaWCoinC = 100_000,
                DeltaWCoinP = 25_000,
                DeltaGoblinPoints = 5_000
            }).GetAwaiter().GetResult();
            assertTrue(coinRes.Success, "Currency adjust should succeed");
            assertTrue(svc.Current.WCoinC == 100_000 && svc.Current.WCoinP == 25_000 && svc.Current.GoblinPoints == 5_000, "Coins should match deltas");

            var vzRes = provider.SetVaultZenAsync(accs[0].AccountId, 1_500_000_000u).GetAwaiter().GetResult();
            assertTrue(vzRes.Success && svc.Current.VaultZen == 1_500_000_000u, "Vault zen should persist");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void TestCharacterStatsAndSkills(Action<bool, string> assertTrue)
    {
        string dir = CreateTempDir();
        try
        {
            string savePath = Path.Combine(dir, "save.json");
            using var svc = new OfflineSaveService(savePath, NullLoggerFactory.Instance);
            svc.LoadOrCreate();
            var liveState = new CharacterState(NullLoggerFactory.Instance);
            svc.ApplyToCharacterState(liveState);

            var provider = new OfflineJsonAdminProvider(
                svc,
                liveStateProvider: () => liveState,
                mainThreadDispatcher: a => a());

            string charId = svc.Current.Character.Name;
            var res = provider.UpdateCharacterStatsAsync(charId, new CharacterStatsPatch
            {
                Class = CharacterClassNumber.BladeMaster,
                Level = 400,
                Resets = 12,
                GrandResets = 2,
                Strength = 20000,
                Agility = 15000,
                Vitality = 10000,
                Energy = 5000,
                Zen = 1_234_567_890u,
                CtlCode = 32,
                RestoreVitals = true
            }).GetAwaiter().GetResult();

            assertTrue(res.Success, "Stat patch should succeed");
            assertTrue(liveState.Strength == 20000 && liveState.Agility == 15000, "Live stats should update immediately");
            assertTrue(liveState.InventoryZen == 1_234_567_890u, "Live Zen should update immediately");
            assertTrue(liveState.MaximumHealth > 10000, "Max HP should recalculate from Vitality");
            assertTrue(svc.Current.Character.Resets == 12 && svc.Current.Character.GrandResets == 2, "Resets/GR should persist");

            var skRes = provider.UpsertSkillsAsync(charId, new[]
            {
                new AdminSkillEntry { SkillId = 41, SkillLevel = 1 },
                new AdminSkillEntry { SkillId = 43, SkillLevel = 1 }
            }).GetAwaiter().GetResult();
            assertTrue(skRes.Success && liveState.GetSkills().Count() == 2, "Skills should sync to live CharacterState");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void TestStorageItemCrud(Action<bool, string> assertTrue)
    {
        string dir = CreateTempDir();
        try
        {
            string savePath = Path.Combine(dir, "save.json");
            using var svc = new OfflineSaveService(savePath, NullLoggerFactory.Instance);
            svc.LoadOrCreate();
            var liveState = new CharacterState(NullLoggerFactory.Instance);
            svc.ApplyToCharacterState(liveState);

            var provider = new OfflineJsonAdminProvider(
                svc,
                liveStateProvider: () => liveState,
                mainThreadDispatcher: a => a());

            string charId = svc.Current.Character.Name;
            string accId = svc.Current.AccountName;

            var sword = new AdminItemSpec
            {
                Group = 0,
                Number = 22, // Bone Blade
                Level = 15,
                Durability = 10,
                OptionLevel = 7,
                HasLuck = true,
                HasSkill = true,
                ExcellentFlags = 0x3F,
                HasGuardian = true
            };
            sword.DataHex = AdminCatalog.BuildDataHex(sword);
            assertTrue(!string.IsNullOrEmpty(sword.DataHex), "Encoded DataHex should be non-empty");

            var addInv = provider.AddItemAsync(charId, StorageKind.Inventory, sword).GetAwaiter().GetResult();
            assertTrue(addInv.Success && addInv.AssignedSlot.HasValue, "Add inventory item should succeed");

            var addVault = provider.AddItemAsync(accId, StorageKind.Vault, sword.Clone()).GetAwaiter().GetResult();
            assertTrue(addVault.Success && addVault.AssignedSlot.HasValue, "Add vault item should succeed");
            assertTrue(liveState.GetVaultItems().Count == 1, "Live vault should sync immediately");

            var updatedSword = sword.Clone();
            updatedSword.Level = 13;
            updatedSword.Durability = 1;
            var updRes = provider.UpdateItemAsync(charId, StorageKind.Inventory, addInv.AssignedSlot!.Value, updatedSword).GetAwaiter().GetResult();
            assertTrue(updRes.Success, "Update inventory item should succeed");

            var repairRes = provider.RepairAllItemsAsync(charId, StorageKind.Inventory).GetAwaiter().GetResult();
            assertTrue(repairRes.Success, "RepairAll should succeed");

            var rmRes = provider.RemoveItemAsync(charId, StorageKind.Inventory, addInv.AssignedSlot.Value).GetAwaiter().GetResult();
            assertTrue(rmRes.Success, "Remove item should succeed");

            var clrRes = provider.ClearStorageAsync(accId, StorageKind.Vault).GetAwaiter().GetResult();
            assertTrue(clrRes.Success && svc.Current.VaultItems.Count == 0, "Clear vault should empty vault");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void TestPresetsAndBackupRestore(Action<bool, string> assertTrue)
    {
        string dir = CreateTempDir();
        try
        {
            string savePath = Path.Combine(dir, "save.json");
            using var svc = new OfflineSaveService(savePath, NullLoggerFactory.Instance);
            svc.LoadOrCreate();

            var preset = AdminCatalog.BuildClass380Preset(CharacterClassNumber.BladeMaster, fullExc: true);
            assertTrue(preset.Count >= 10, "BladeMaster 380 preset should include weapons, armor, wing, accessories");
            assertTrue(preset.All(p => p.Level == 15 && p.ExcellentFlags == 0x3F), "Preset items should be +15 Full Exc");

            var jewels = AdminCatalog.BuildJewelPackPreset();
            assertTrue(jewels.Count == 7, "Jewel pack should have 7 jewels");

            var provider = new OfflineJsonAdminProvider(svc, mainThreadDispatcher: a => a(), liveStateProvider: () => null);
            string accId = svc.Current.AccountName;
            provider.AdjustCurrenciesAsync(accId, new AdminCurrencyAdjustRequest { DeltaWCoinC = 50_000 }).GetAwaiter().GetResult();

            var bk = provider.CreateBackupAsync("test").GetAwaiter().GetResult();
            assertTrue(bk.Success, "Backup creation should succeed");
            var backups = provider.ListBackupsAsync().GetAwaiter().GetResult();
            assertTrue(backups.Count == 1, "Should list 1 backup");

            // Mutate after backup
            provider.AdjustCurrenciesAsync(accId, new AdminCurrencyAdjustRequest { DeltaWCoinC = -40_000 }).GetAwaiter().GetResult();
            assertTrue(svc.Current.WCoinC == 10_000, "WCoinC should be 10,000 before restore");

            var restore = provider.RestoreBackupAsync(backups[0].FileName).GetAwaiter().GetResult();
            assertTrue(restore.Success && svc.Current.WCoinC == 50_000, "Restore should recover WCoinC=50,000");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void TestCatalogAndLocalization(Action<bool, string> assertTrue)
    {
        var items = AdminCatalog.SearchItems(0, "Bone", maxResults: 10);
        assertTrue(items.Any(i => i.Group == 0 && i.Number == 22), "Should find Bone Blade (0,22) in embedded S6 item.bmd");

        var maps = AdminCatalog.GetMaps();
        assertTrue(maps.Any(m => m.MapId == 0 && m.Name == "Lorencia"), "MapDatabase should contain Lorencia");

        string dir = CreateTempDir();
        try
        {
            string overrideFile = Path.Combine(dir, "items_vi.json");
            File.WriteAllText(overrideFile, """{ "0:22": "Kiếm Xương" }""");
            var loc = new DefaultAdminNameLocalizer();
            assertTrue(loc.GetItemName(0, 22, "Bone Blade") == "Bone Blade", "Default should stay original English");
            loc.LoadItemOverridesFromFile(overrideFile);
            assertTrue(loc.GetItemName(0, 22, "Bone Blade") == "Kiếm Xương", "Override JSON should localize item name");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
