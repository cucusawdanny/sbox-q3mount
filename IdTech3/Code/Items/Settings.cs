namespace IdTech3;

public static partial class Q3Settings
{
	// items
	public static bool ItemRespawn => Flag( "q3_item_respawn", true );
	/// <summary>Seconds for every item to come back; 0 uses the game's own times.</summary>
	public static float ItemRespawnTime => Math.Max( 0, Number( "q3_item_respawn_time", 0 ) );

	// effects
	public static bool Marks => Flag( "q3_marks", true );
	/// <summary>Milliseconds a spent casing stays; 0 for none.</summary>
	public static float BrassTime => Math.Clamp( Number( "q3_brass_time", 1500 ), 0, 10000 );
	/// <summary>Milliseconds the railgun's beam stays.</summary>
	public static float RailTime => Math.Clamp( Number( "q3_rail_time", 400 ), 100, 3000 );
	public static bool Gibs => Flag( "q3_gibs", true );
}
