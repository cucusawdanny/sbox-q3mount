namespace IdTech3;

/// <summary>
/// Options for the Quake III mount, its items, weapons and bots. They are plain console variables named q3_*, read by name,
/// so the mount works without anything defining them (the defaults here apply) and an optional add-on can
/// provide the menu and the variables themselves.
/// </summary>
public static partial class Q3Settings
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
		if ( Cache.TryGetValue( name, out var known ) && Time.Now - known.At is >= 0 and < 0.5f ) return known.Value; // time starts over with a new scene: an older stamp is stale
		var value = ConsoleSystem.GetValue( name, null );
		Cache[name] = (value, Time.Now);
		return value ?? fallback;
	}

	/// <summary>World units per Quake III unit (1 = Quake III's own size, 1.2 = the GMod addons'), from the next map.</summary>
	public static float WorldScale => Math.Clamp( Number( "q3_world_scale", 1.2f ), 0.5f, 3f );

	/// <summary>Loudness of every sound of the game, 0 to 1 (its samples are mastered hot).</summary>
	public static float Volume => Math.Clamp( Number( "q3_sfx_volume", 0.7f ), 0, 1 );

	internal static float Number( string name, float fallback ) =>
		float.TryParse( Raw( name, null ), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v ) ? v : fallback;

	internal static bool Flag( string name, bool fallback ) => Raw( name, null ) switch
	{
		"1" or "true" or "True" => true,
		"0" or "false" or "False" => false,
		_ => fallback
	};

	/// <summary>The sandbox's own npc_notarget switch: NPCs, bots included, ignore players while it is on.</summary>
	public static bool Unseen( GameObject who ) => who.Components.Get<PlayerController>() is not null && Flag( "npc_notarget", false );

}
