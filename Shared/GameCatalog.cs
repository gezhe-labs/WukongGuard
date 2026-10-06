#nullable disable
using System;
using System.Collections.Generic;

namespace RegretPill.Shared
{
    public static class ProductInfo
    {
        public const string Version = "0.6.0-dev2";
    }

    public sealed class GameDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public string BackendId { get; }
        public string SteamAppId { get; }
        public string DirectoryName { get; }
        public string ExecutableRelativePath { get; }
        public string ModRelativePath { get; }
        public bool RuntimeValidated { get; }

        public GameDefinition(string id, string name, string backendId, string steamAppId,
            string directoryName, string executableRelativePath, string modRelativePath, bool runtimeValidated)
        {
            GamePaths.ValidateId(id);
            Id = id; Name = name; BackendId = backendId; SteamAppId = steamAppId;
            DirectoryName = directoryName; ExecutableRelativePath = executableRelativePath;
            ModRelativePath = modRelativePath; RuntimeValidated = runtimeValidated;
        }
    }

    public static class GameCatalog
    {
        public const string WukongId = "black-myth-wukong";
        public const string PhantomBladeZeroId = "phantom-blade-zero";
        public static readonly GameDefinition Wukong = new GameDefinition(WukongId, "黑神话：悟空",
            "b1-csharp", "2358720", "BlackMythWukong", "b1/Binaries/Win64/b1-Win64-Shipping.exe",
            "b1/Binaries/Win64/CSharpLoader/Mods/WukongGuard", true);
        // Executable and installation layout deliberately remain unknown until measured on PC.
        public static readonly GameDefinition PhantomBladeZero = new GameDefinition(PhantomBladeZeroId,
            "影之刃零", "ue4ss-candidate", "4115450", null, null, null, false);
        public static IReadOnlyList<GameDefinition> All { get; } = new[] { Wukong, PhantomBladeZero };

        public static GameDefinition Get(string id)
        {
            foreach (var game in All) if (game.Id == id) return game;
            throw new ArgumentException("Unknown game: " + id, nameof(id));
        }
    }
}
