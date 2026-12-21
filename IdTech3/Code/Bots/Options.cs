namespace IdTech3;

public static partial class Q3Options
{
	// bots
	[ConVar( "q3_skill", ConVarFlags.Saved, Help = "Skill of bots added without one, 1 (easy) to 5 (nightmare)" )]
	public static int Skill { get; set; } = 3;

	[ConVar( "q3_respawn", ConVarFlags.Saved, Help = "Bots come back after dying" )]
	public static bool Respawn { get; set; } = true;

	[ConVar( "q3_respawn_delay", ConVarFlags.Saved, Help = "Seconds before a dead bot respawns; -1 is the game's own (1.7 to 2 s)" )]
	public static float RespawnDelay { get; set; } = -1;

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
}
