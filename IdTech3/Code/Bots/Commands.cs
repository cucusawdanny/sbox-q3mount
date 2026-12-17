namespace IdTech3;

/// <summary>What a player has told a bot to do.</summary>
public enum Q3Order { Free, Follow, Defend, Attack }

/// <summary>
/// Console commands for running a match on an idTech 3 map. On the match component because the engine
/// registers a mount's components, not its static classes.
/// </summary>
public sealed partial class Q3Match
{
	static Scene Current => Sandbox.Game.ActiveScene;

	static PlayerController LocalPlayer => Current?.GetAllComponents<PlayerController>().FirstOrDefault( p => !p.IsProxy );

	/// <summary>notarget: bots stop seeing and hearing you (the cheat of the same name). Again to switch it off.</summary>
	[ConCmd( "notarget" )]
	public static void NoTarget()
	{
		if ( LocalPlayer is not { } player ) return;
		bool on = !Q3Settings.Unseen( player.GameObject );
		player.GameObject.Tags.Set( "notarget", on );
		player.GameObject.Tags.Set( "target", !on );
		Current?.GetAllComponents<Q3Match>().FirstOrDefault()?.Say( on ? "notarget ON" : "notarget OFF" );
	}

	/// <summary>q3_say hello there: the bots hear it and one answers, from the chat files.</summary>
	[ConCmd( "q3_say" )]
	public static void PlayerSays( string text = "" )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;
		var who = LocalPlayer?.GameObject.Name ?? "Player";
		Current?.GetAllComponents<Q3Match>().FirstOrDefault()?.Say( $"{who}: {text}" );
		Bot.Heard( text, who );
	}

	/// <summary>q3_addbot sarge [skill 1-5]</summary>
	[ConCmd( "q3_addbot" )]
	public static void AddBot( string name, int skill = 0 )
	{
		if ( !Networking.IsHost || Current?.GetAllComponents<BotMap>().FirstOrDefault() is not { } map
			|| GameData.Find( map.Game ) is not { } game ) return;

		var prefab = GameObject.GetPrefab( $"mount://{game.Ident}/entities/npcs/{game.Dir}_{name.ToLowerInvariant()}.prefab" );
		var spawns = Current.GetAllComponents<SpawnPoint>().ToArray();
		if ( prefab is null || spawns.Length == 0 )
		{
			Log.Warning( $"q3_addbot: no character '{name}', or no spawn point" );
			return;
		}

		var go = prefab.Clone( Sandbox.Game.Random.FromArray( spawns ).WorldPosition );
		if ( go.GetComponent<Bot>() is { } bot ) bot.Skill = skill > 0 ? Math.Clamp( skill, 1, 5 ) : Q3Settings.Skill;
		go.NetworkSpawn();
	}

	/// <summary>q3_mode dm|tdm|ctf</summary>
	[ConCmd( "q3_mode" )]
	public static void SetMode( string mode )
	{
		if ( !Networking.IsHost || Current is null ) return;
		var match = Q3Match.For( Current );
		match.Mode = mode.ToLowerInvariant() switch
		{
			"tdm" => Q3Mode.TeamDeathmatch,
			"ctf" => Q3Mode.CaptureTheFlag,
			_ => Q3Mode.Deathmatch
		};
		foreach ( var bot in Registry<Bot>.All ) bot.Team = 0;
	}

	/// <summary>q3_order follow|defend|attack|free [red|blue]: all bots, or one team's.</summary>
	[ConCmd( "q3_order" )]
	public static void Order( string order, string team = "" )
	{
		if ( !Networking.IsHost || Current is null || !Enum.TryParse<Q3Order>( order, true, out var what ) ) return;
		int only = team.ToLowerInvariant() switch { "red" => Q3Match.Red, "blue" => Q3Match.Blue, _ => 0 };
		var player = LocalPlayer;

		foreach ( var bot in Registry<Bot>.All.Where( b => only == 0 || b.Team == only ) )
			bot.Obey( what, player?.GameObject );
	}
}
