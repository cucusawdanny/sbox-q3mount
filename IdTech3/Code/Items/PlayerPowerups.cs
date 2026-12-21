namespace IdTech3;

/// <summary>
/// The powerups a player holds, from picking up the map's items: quad damage triples the guns, haste speeds the guns up by a
/// third, regeneration heals. Each lasts thirty seconds, as in the game.
/// </summary>
[Title( "idTech3 Player Powerups" ), Category( "idTech3" ), Icon( "bolt" )]
public sealed class PlayerPowerups : Component, IQ3Powerups
{
	readonly Dictionary<string, TimeUntil> _held = new();
	TimeUntil _regen;

	/// <summary>The powerups the player can use here.</summary>
	public static bool Supported( string item ) => item is "item_quad" or "item_haste" or "item_regen";

	/// <summary>target_remove_powerups.</summary>
	public void Clear() => _held.Clear();

	public bool Has( string item ) => _held.TryGetValue( item, out var left ) && !left;

	public void Give( string item, string game )
	{
		_held[item] = 30;
		Effects.Play( game, "sound/items/poweruprespawn.wav", WorldPosition );
	}

	/// <summary>Quad damage three times the damage, as the bots' quad.</summary>
	public static float DamageScale( GameObject who ) => who?.GetComponent<PlayerPowerups>() is { } p && p.Has( "item_quad" ) ? 3 : 1;

	/// <summary>Haste fires a third faster.</summary>
	public static float FireScale( GameObject who ) => who?.GetComponent<PlayerPowerups>() is { } p && p.Has( "item_haste" ) ? 1 / 1.3f : 1;

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !Has( "item_regen" ) || !_regen ) return;
		_regen = 1;
		foreach ( var component in GameObject.Components.GetAll( FindMode.EverythingInSelfAndAncestors ) )
		{
			var type = TypeLibrary.GetType( component.GetType() );
			var value = type?.GetProperty( "Health" );
			var max = type?.GetProperty( "MaxHealth" );
			if ( value?.PropertyType != typeof( float ) || max?.PropertyType != typeof( float ) ) continue;
			var now = (float)value.GetValue( component );
			var limit = (float)max.GetValue( component ) * 2;
			if ( now < limit ) value.SetValue( component, MathF.Min( limit, now + (now < 100 ? 15 : 5) ) );
			return;
		}
	}
}
