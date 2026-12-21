namespace IdTech3;

/// <summary>Bots on a loaded map: they read its own navigation file, or generate a mesh when it has none.</summary>
sealed partial class MapLoader
{
	partial void BotsLoaded( GameObject world )
	{
		var navigation = $"maps/{MapName}.aas";
		var bots = world.AddComponent<BotMap>();
		bots.Game = _game.Key;
		bots.NavigationFile = _game.Fs.Exists( navigation ) ? navigation : null;
	}
}

public abstract partial class IdTech3Mount
{
	static partial void RegisterBots( MountContext context, GameData game, IReadOnlyList<string> files ) => BotPrefab.Register( context, game, files );
}
