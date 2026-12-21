namespace IdTech3;

/// <summary>
/// The console variables behind <see cref="Q3Settings"/>: bot skill, respawning, ammo, chat, friendly fire, limits,
/// item respawn, marks, brass and rail trail time. Type <c>q3_</c> in the console to list them, for example
/// <c>q3_skill 5</c>. They are saved between sessions. <see cref="Q3Settings"/> reads them by name and has its
/// own defaults, so this file can be moved to a separate add-on without changing anything else.
/// </summary>
public static partial class Q3Options
{
	[ConVar( "q3_sfx_volume", ConVarFlags.Saved, Help = "Loudness of weapons, bots and map sounds, 0 to 1" )]
	public static float Volume { get; set; } = 0.7f;
}
