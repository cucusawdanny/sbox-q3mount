namespace IdTech3;

public static partial class Q3Options
{
	// items
	[ConVar( "q3_item_respawn", ConVarFlags.Saved, Help = "Items come back after being picked up" )]
	public static bool ItemRespawn { get; set; } = true;

	[ConVar( "q3_item_respawn_time", ConVarFlags.Saved, Help = "Seconds for every item to come back; 0 uses Quake III's own times" )]
	public static float ItemRespawnTime { get; set; }

	// effects
	[ConVar( "q3_marks", ConVarFlags.Saved, Help = "Bullet and explosion marks on walls" )]
	public static bool Marks { get; set; } = true;

	[ConVar( "q3_brass_time", ConVarFlags.Saved, Help = "Milliseconds a spent casing stays; 0 for none" )]
	public static float BrassTime { get; set; } = 1500;

	[ConVar( "q3_rail_time", ConVarFlags.Saved, Help = "Milliseconds the railgun beam stays" )]
	public static float RailTime { get; set; } = 400;

	[ConVar( "q3_gibs", ConVarFlags.Saved, Help = "Bodies burst into gibs" )]
	public static bool Gibs { get; set; } = true;
}
