namespace IdTech3;

public static partial class Q3Settings
{
	// bots
	/// <summary>Skill of a bot added without one, 1 to 5.</summary>
	public static int Skill => Math.Clamp( (int)Number( "q3_skill", 3 ), 1, 5 );
	public static bool Respawn => Flag( "q3_respawn", true );
	public static float RespawnDelay => Number( "q3_respawn_delay", -1 ) is var d && d < 0
		// the game: respawn is allowed 1.7 s after death (player_die) and the bot presses fire 1 to 2 s in (AIEnter_Respawn)
		? MathF.Max( 1.7f, 1 + Sandbox.Game.Random.Float( 0, 1 ) ) : Math.Min( d, 30 );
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

}
