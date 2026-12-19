namespace IdTech3;

/// <summary>
/// Size of the Quake III world in s&amp;box units per Quake III unit (q3_world_scale, like the GMod addons' 1.2).
/// Maps, models, bots, items, speeds and gravity all grow together, so the game plays the same, only bigger
/// beside s&amp;box's own content. Read once a session: a change applies after the game restarts.
/// </summary>
public static class Q3Scale
{
	static float? _s;

	/// <summary>The scale in use, read once a session: models are built once, so a change applies after a restart.</summary>
	public static float S => _s ??= Q3Settings.WorldScale;

	/// <summary>Called by the map loader: the scale the map is built at.</summary>
	public static float Lock() => S;

	/// <summary>A Quake III distance or speed in world units.</summary>
	public static float U( float q3 ) => q3 * S;
	public static Vector3 U( Vector3 q3 ) => q3 * S;

	/// <summary>Quake III gravity, 800 units/s², in world units.</summary>
	public static float Gravity => 800 * S;
}
