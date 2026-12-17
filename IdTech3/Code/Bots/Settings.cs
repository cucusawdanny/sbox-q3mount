namespace IdTech3;

/// <summary>
/// Options for the Quake III bots, items and effects. They are plain console variables named q3_*, read by name,
/// so the mount works without anything defining them (the defaults here apply) and an optional add-on can
/// provide the menu and the variables themselves.
/// </summary>
public static class Q3Settings
{
	static readonly Dictionary<string, (string Value, float At)> Cache = new();
	static readonly Dictionary<string, string> Overrides = new();

	/// <summary>Set an option from code, ahead of the console variable. Used by tests and by add-ons that keep their own state.</summary>
	public static void Set( string name, string value )
	{
		if ( value is null ) Overrides.Remove( name );
		else Overrides[name] = value;
	}

	static string Raw( string name, string fallback )
	{
		if ( Overrides.TryGetValue( name, out var forced ) ) return forced;
		// the console is asked twice a second at most
		if ( Cache.TryGetValue( name, out var known ) && Time.Now - known.At < 0.5f ) return known.Value;
		var value = ConsoleSystem.GetValue( name, null );
		Cache[name] = (value, Time.Now);
		return value ?? fallback;
	}

	/// <summary>Loudness of every sound of the game, 0 to 1 (its samples are mastered hot).</summary>
	public static float Volume => Math.Clamp( Number( "q3_volume", 0.25f ), 0, 1 );

	static float Number( string name, float fallback ) =>
		float.TryParse( Raw( name, null ), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : fallback;

	static bool Flag( string name, bool fallback ) => Raw( name, null ) switch
	{
		"1" or "true" or "True" => true,
		"0" or "false" or "False" => false,
		_ => fallback
	};

	/// <summary>
	/// Bots do not see or hear this object: the notarget command tags it, or the console variable q3_notarget 1
	/// makes every player start that way (a "target" tag, from the command, takes it back).
	/// </summary>
	public static bool Unseen( GameObject who ) =>
		who.Tags.Has( "notarget" ) || (!who.Tags.Has( "target" ) && Flag( "q3_notarget", true ));

	// bots
	/// <summary>Skill of a bot added without one, 1 to 5.</summary>
	public static int Skill => Math.Clamp( (int)Number( "q3_skill", 3 ), 1, 5 );
	public static bool Respawn => Flag( "q3_respawn", true );
	public static float RespawnDelay => Math.Clamp( Number( "q3_respawn_delay", 3 ), 0, 30 );
	/// <summary>Seconds a corpse stays when bots do not respawn.</summary>
	public static float CorpseTime => Math.Clamp( Number( "q3_corpse_time", 5 ), 0, 60 );
	public static bool InfiniteAmmo => Flag( "q3_infinite_ammo", false );
	public static bool AllWeapons => Flag( "q3_all_weapons", false );
	/// <summary>Bots talk after kills and deaths.</summary>
	public static bool Chat => Flag( "q3_bot_chat", true );
	public static bool FriendlyFire => Flag( "q3_friendlyfire", false );
	public static float DamageScale => Math.Clamp( Number( "q3_damage_scale", 1 ), 0, 5 );

	// match
	/// <summary>Frags to win a deathmatch; 0 for no limit. Negative leaves it to the match.</summary>
	public static int FragLimit => (int)Number( "q3_fraglimit", -1 );
	public static int CaptureLimit => (int)Number( "q3_capturelimit", -1 );

	// items
	public static bool ItemRespawn => Flag( "q3_item_respawn", true );
	/// <summary>Seconds for every item to come back; 0 uses the game's own times.</summary>
	public static float ItemRespawnTime => Math.Max( 0, Number( "q3_item_respawn_time", 0 ) );

	// effects
	public static bool Marks => Flag( "q3_marks", true );
	/// <summary>Milliseconds a spent casing stays; 0 for none.</summary>
	public static float BrassTime => Math.Clamp( Number( "q3_brass_time", 1500 ), 0, 10000 );
	/// <summary>Milliseconds the railgun's beam stays.</summary>
	public static float RailTime => Math.Clamp( Number( "q3_rail_time", 600 ), 100, 3000 );
	public static bool Gibs => Flag( "q3_gibs", true );
}
