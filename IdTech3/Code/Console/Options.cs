namespace IdTech3;

/// <summary>
/// The console variables behind <see cref="Q3Settings"/>: bot skill, respawning, ammo, chat, friendly fire, limits,
/// item respawn, marks, brass and rail trail time. Type <c>q3_</c> in the console to list them, for example
/// <c>q3_skill 5</c>. They are saved between sessions. <see cref="Q3Settings"/> reads them by name and has its
/// own defaults, so this file can be moved to a separate add-on without changing anything else.
/// </summary>
public static class Q3Options
{
	// bots
	[ConVar( "q3_skill", ConVarFlags.Saved, Help = "Skill of bots added without one, 1 (easy) to 5 (nightmare)" )]
	public static int Skill { get; set; } = 3;

	[ConVar( "q3_respawn", ConVarFlags.Saved, Help = "Bots come back after dying" )]
	public static bool Respawn { get; set; } = true;

	[ConVar( "q3_respawn_delay", ConVarFlags.Saved, Help = "Seconds before a dead bot respawns" )]
	public static float RespawnDelay { get; set; } = 3;

	[ConVar( "q3_corpse_time", ConVarFlags.Saved, Help = "Seconds a corpse stays when bots do not respawn" )]
	public static float CorpseTime { get; set; } = 5;

	[ConVar( "q3_infinite_ammo", ConVarFlags.Saved, Help = "Bots never run out of ammo" )]
	public static bool InfiniteAmmo { get; set; }

	[ConVar( "q3_all_weapons", ConVarFlags.Saved, Help = "Bots spawn with every weapon" )]
	public static bool AllWeapons { get; set; }

	[ConVar( "q3_bot_chat", ConVarFlags.Saved, Help = "Bots talk after kills and deaths" )]
	public static bool BotChat { get; set; } = true;

	[ConVar( "q3_friendlyfire", ConVarFlags.Saved, Help = "Team mates can hurt each other" )]
	public static bool FriendlyFire { get; set; }

	[ConVar( "q3_damage_scale", ConVarFlags.Saved, Help = "Multiplier on the damage bots take, 0 to 5" )]
	public static float DamageScale { get; set; } = 1;

	// match
	[ConVar( "q3_fraglimit", ConVarFlags.Saved, Help = "Frags to win a deathmatch; 0 for none, -1 to leave it to the match" )]
	public static int FragLimit { get; set; } = -1;

	[ConVar( "q3_capturelimit", ConVarFlags.Saved, Help = "Captures to win capture the flag; 0 for none, -1 to leave it to the match" )]
	public static int CaptureLimit { get; set; } = -1;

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
	public static float RailTime { get; set; } = 600;

	[ConVar( "q3_volume", ConVarFlags.Saved, Help = "Loudness of weapons, bots and map sounds, 0 to 1" )]
	public static float Volume { get; set; } = 0.25f;

	[ConVar( "q3_notarget", ConVarFlags.None, Help = "Bots do not see or hear the player while the mount is being playtested (the notarget command toggles it)" )]
	public static bool NoTarget { get; set; } = true;

	[ConVar( "q3_gibs", ConVarFlags.Saved, Help = "Bodies burst into gibs" )]
	public static bool Gibs { get; set; } = true;
}
// touch
// touch
