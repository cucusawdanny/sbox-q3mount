using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>Who a map's damage reaches: players and bots, by their hull.</summary>
static class Victims
{
	/// <summary>Players and live bots whose hull overlaps the box.</summary>
	public static IEnumerable<GameObject> In( Scene scene, BBox box )
	{
		foreach ( var pc in scene.GetAllComponents<PlayerController>() )
		{
			if ( pc.IsProxy ) continue;
			var r = MathF.Max( pc.BodyRadius, 1 );
			if ( box.Overlaps( new BBox( pc.WorldPosition + new Vector3( -r, -r, 2 ), pc.WorldPosition + new Vector3( r, r, MathF.Max( pc.BodyHeight, 8 ) ) ) ) ) yield return pc.GameObject;
		}
		foreach ( var bot in Registry<Bot>.All )
		{
			if ( !bot.IsValid() || !bot.Alive || bot.Scene != scene ) continue;
			var p = bot.WorldPosition;
			if ( box.Overlaps( new BBox( p + new Vector3( -U( 15 ), -U( 15 ), U( 2 ) ), p + new Vector3( U( 15 ), U( 15 ), U( 56 ) ) ) ) ) yield return bot.GameObject;
		}
	}

	/// <summary>Hurt someone. Big hits burst the body into gibs, as in the game (health below -40).</summary>
	public static void Hurt( GameObject who, float amount, GameObject by, bool crush )
	{
		var tags = new TagSet();
		if ( crush ) tags.Add( "crush" );
		if ( amount >= 100 ) tags.Add( "gib_always" );
		var info = new DamageInfo( amount, by, by ) { Tags = tags };
		if ( who.GetComponent<Bot>() is { } bot ) { ((Component.IDamageable)bot).OnDamage( info ); return; }
		foreach ( var d in who.Components.GetAll<Component.IDamageable>( FindMode.EverythingInSelfAndAncestors ) ) d.OnDamage( info );
	}
}

/// <summary>
/// trigger_hurt: whoever stands in it is hurt every tenth of a second (a second with SLOW). It can start off and is
/// switched by its targets (spawnflags 1, 2); the damage of a pit or a trap bursts the body.
/// </summary>
[Title( "idTech3 Hurt Trigger" ), Category( "idTech3" ), Icon( "healing" )]
public sealed class Q3Hurt : Component, IId3Usable
{
	[Property] public float Damage { get; set; } = 5;
	[Property] public float Rate { get; set; } = 0.1f;
	[Property] public bool On { get; set; } = true;
	[Property] public bool Toggle { get; set; }

	TimeUntil _next;

	void IId3Usable.Use( GameObject activator ) => On = Toggle ? !On : true;

	protected override void OnFixedUpdate()
	{
		if ( !On || !_next || GetComponent<Collider>() is not { } c ) return;
		_next = Rate;
		foreach ( var who in Victims.In( Scene, c.GetWorldBounds() ).ToArray() ) Victims.Hurt( who, Damage, GameObject, false );
	}
}

/// <summary>
/// What a moving brush does to those in its way (G_MoverPush): a swinging one (the pendulum blades of q3dm15, a bobbing platform)
/// kills what it cannot push aside, and bursts it; a door, lift or train hurts for its "dmg" while it moves into someone.
/// </summary>
[Title( "idTech3 Crusher" ), Category( "idTech3" ), Icon( "gavel" )]
public sealed class Crusher : Component
{
	[Property] public float Damage { get; set; } = 2;
	/// <summary>Swinging movers kill outright.</summary>
	[Property] public bool Kill { get; set; }

	Vector3 _last;
	Rotation _lastRotation;
	TimeUntil _next;
	readonly Dictionary<GameObject, float> _inside = [];

	protected override void OnStart() { _last = WorldPosition; _lastRotation = WorldRotation; }

	protected override void OnFixedUpdate()
	{
		bool moving = (WorldPosition - _last).LengthSquared > 0.0001f || Rotation.Difference( _lastRotation, WorldRotation ).Angle() > 0.01f;
		_last = WorldPosition;
		_lastRotation = WorldRotation;
		if ( !moving || GetComponent<Collider>() is not { } c ) { _inside.Clear(); return; }

		var box = c.GetWorldBounds();
		var now = Victims.In( Scene, box ).Where( who => Overlaps( who, c ) ).ToList();
		foreach ( var gone in _inside.Keys.Where( k => !now.Contains( k ) ).ToArray() ) _inside.Remove( gone );
		foreach ( var who in now )
		{
			// a bot riding this platform is carried, not crushed (4 of 6 died stepping on q3dm19's lifts)
			if ( who.GetComponent<Bot>() is { Platform: { } carried } && carried.GameObject == GameObject ) continue;
			_inside[who] = _inside.GetValueOrDefault( who ) + Time.Delta;
			// a player is pushed out by the physics; what is still inside after a moment had no room. Bots are not pushed
			bool stuck = who.GetComponent<Bot>() is not null || _inside[who] > 0.15f;
			if ( !stuck ) continue;
			if ( Kill ) Victims.Hurt( who, 99999, GameObject, true );
			else if ( _next ) { _next = 0.1f; Victims.Hurt( who, Damage, GameObject, true ); }
		}
	}

	/// <summary>Inside the real shape of the mover, not just its bounding box.</summary>
	bool Overlaps( GameObject who, Collider mover )
	{
		var feet = who.WorldPosition;
		var hull = new BBox( new Vector3( -U( 13 ), -U( 13 ), U( 4 ) ), new Vector3( U( 13 ), U( 13 ), U( 52 ) ) );
		foreach ( var hit in Scene.Trace.Box( hull, feet, feet ).IgnoreGameObjectHierarchy( who ).WithoutTags( "trigger" ).RunAll() )
			if ( hit.GameObject.IsValid() && (hit.GameObject == GameObject || hit.GameObject.IsDescendant( GameObject )) ) return true;
		return false;
	}
}
