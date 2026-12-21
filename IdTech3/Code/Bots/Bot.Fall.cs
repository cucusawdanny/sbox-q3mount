using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>A bot with nothing under its feet falls, with the game's gravity, and is hurt by a hard landing.</summary>
public sealed partial class Bot
{
	/// <summary>
	/// The scene's gravity, so bots fall like everything else in s&box (the game's g_gravity is 800, as the scene's usually is).
	/// </summary>
	// Quake III's own gravity (g_gravity 800), at the world scale
	static float Gravity => Q3Scale.Gravity;

	/// <summary>Bots fall when there is nothing under them (off only for tests).</summary>
	public static bool Falls = true;
	/// <summary>Frames spent falling, for tests.</summary>
	public static int FallFrames;

	float _fallSpeed;
	Vector3 _drift;
	Bobbing _deck;
	Vector3 _deckAt;
	float _fallTick;
	TimeUntil _launched;
	ViewVolumes _volumes;

	bool InLiquid()
	{
		_volumes ??= Scene.GetAllComponents<ViewVolumes>().FirstOrDefault();
		if ( _volumes is null ) return false;
		foreach ( var v in _volumes.Volumes )
			if ( v.Liquid && ViewVolumes.Contains( v, Origin ) ) return true;
		return false;
	}

	SceneTraceResult Ground( Vector3 from, Vector3 to ) =>
		Scene.Trace.Ray( from, to ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "npc", "player", "trigger", "missile" ).Run();

	/// <summary>True while the bot is dropping (and so has no route to walk).</summary>
	bool Fall()
	{
		if ( !Falls ) return false;
		// a bot standing on a moving platform goes with it (not after a gap in these checks: it walked somewhere else)
		if ( Time.Now - _fallTick > 0.1f ) _deck = null;
		_fallTick = Time.Now;
		if ( _deck.IsValid() ) WorldPosition = _deck.WorldPosition + _deckAt;

		var feet = WorldPosition;
		// a bot on the ground follows it down a step or a slope (STEPSIZE 18) rather than falling off each stair
		float below = _fallSpeed >= -1 ? U( 18 ) : U( 8 );
		// the ray starts a step above the feet: a bot left a few units inside the floor by a route step is lifted back
		// onto it (from 8 above, the ray began inside the floor, found nothing and the bot fell through the map)
		if ( _launched && Ground( feet + Vector3.Up * U( 18 ), feet + Vector3.Down * below ) is { Hit: true, StartedSolid: false } floor )
		{
			var platform = floor.GameObject?.Components.GetInAncestorsOrSelf<Bobbing>();
			if ( platform is not null && platform != _deck ) { _deck = platform; _deckAt = WorldPosition - platform.WorldPosition; }
			else if ( platform is null ) _deck = null;
			_drift = Vector3.Zero;
			if ( _fallSpeed < -1 ) Land();
			else if ( MathF.Abs( floor.EndPosition.z - feet.z ) > 0.5f ) WorldPosition = WorldPosition.WithZ( floor.EndPosition.z );
			_fallSpeed = 0;
			return false;
		}

		bool wet = InLiquid();
		_fallSpeed = wet ? MathF.Max( _fallSpeed - Gravity * 0.2f * Time.Delta, U( -120 ) ) : _fallSpeed - Gravity * Time.Delta;
		var to = feet + (Vector3.Up * _fallSpeed + _drift) * Time.Delta;
		if ( Ground( feet + Vector3.Up * U( 18 ), to ) is { Hit: true, StartedSolid: false } hit )
		{
			WorldPosition = hit.EndPosition;
			_drift = Vector3.Zero;
			Land();
			_fallSpeed = 0;
			return false;
		}

		// out of the world with nothing below: the game kills what falls out of the map
		if ( _fallSpeed < U( -3000 ) && !wet )
		{
			((IDamageable)this).OnDamage( new DamageInfo( 1000, GameObject, GameObject ) );
			return true;
		}

		WorldPosition = to;
		Velocity = Vector3.Down * -_fallSpeed;
		_lost = 0;
		FallFrames++;
		return true;
	}

	/// <summary>Hard landings hurt: past a speed of about 775 for 10, about 630 for 5.</summary>
	void Land()
	{
		if ( InLiquid() ) return;
		float delta = _fallSpeed * _fallSpeed / (S * S) * 0.0001f; // from the speed in Quake III units
		if ( delta > 60 ) { Voice( "fall1" ); ((IDamageable)this).OnDamage( new DamageInfo( 10, GameObject, GameObject ) ); }
		else if ( delta > 40 ) ((IDamageable)this).OnDamage( new DamageInfo( 5, GameObject, GameObject ) );
	}

	/// <summary>A teleporter took it: there, facing that way, with a fresh start on its plans.</summary>
	public void Teleport( Vector3 at, float yaw )
	{
		if ( Travelling ) return;
		Stop();
		_deck = null; _ride = null;
		WorldPosition = at;
		WorldRotation = Rotation.FromYaw( yaw );
		_fallSpeed = 0;
		_drift = Vector3.Zero;
		Transform.ClearInterpolation();
		Telefrag();
	}

	/// <summary>A jump pad threw it: through the air with that velocity until it lands.</summary>
	public void Launch( Vector3 velocity )
	{
		// a route's jump pad step is flown as the pad throws (as the game's bots are: the trigger launches them), so the
		// flight passes what hangs in its way; any other route step is not interrupted by a pad it brushes
		bool onPad = _steps is not null && _step < _steps.Count && _steps[_step].Travel == IdTech3.Formats.AasTravel.JumpPad;
		if ( (Travelling && !onPad) || !_launched ) return;
		// a place it was sent to (not an item it chose) is gone on to after landing
		// (unless this flight is the route's last leg: what it was sent to is taken on the arc). A route needing two
		// flights (q3dm17's decks) had the rest of its steps dropped here and stood where it landed
		bool lastLeg = onPad && _step >= _steps.Count - 1;
		_resume = onPad && _goal < 0 && !lastLeg ? _sentTo : null;
		Stop();
		_fallSpeed = velocity.z;
		_drift = velocity.WithZ( 0 );
		_launched = 0.2f;
	}

	bool _carried;
	Component[] _guns;
	TimeSince _gunsAge = 100;

	/// <summary>Does a physics gun in the scene hold this bot? (the gun is the sandbox's, so it is asked by name)</summary>
	bool GunHolds()
	{
		if ( _guns is null || _gunsAge > 1 )
		{
			_guns = Scene.GetAllComponents<Component>().Where( c => c.GetType().Name == "Physgun" ).ToArray();
			_gunsAge = 0;
		}
		foreach ( var gun in _guns )
		{
			if ( !gun.IsValid() ) continue;
			var method = TypeLibrary.GetType( gun.GetType() )?.GetMethod( "IsGrabbing" );
			if ( method?.Invoke( gun, [GameObject] ) is true ) return true;
		}
		return false;
	}

	/// <summary>
	/// Held by the physics gun: the gun moves the body of the bot's hull, and the bot stands wherever it puts it, with no route
	/// or fall of its own. Let go, it falls from there, or flies off with the speed the gun gave it.
	/// </summary>
	bool Carried()
	{
		var hull = GameObject.Children.FirstOrDefault( c => c.GetComponent<Rigidbody>().IsValid() );
		var body = hull?.GetComponent<Rigidbody>();
		if ( body is null || (!_carried && !body.MotionEnabled) ) return false;

		if ( !_carried )
		{
			_carried = true;
			Stop();
			_fallSpeed = 0;
			_drift = Vector3.Zero;
		}

		if ( !GunHolds() )
		{
			_carried = false;
			var speed = body.Velocity;
			body.MotionEnabled = false;
			hull.LocalPosition = Vector3.Zero;
			hull.LocalRotation = Rotation.Identity;
			_launched = 0;
			if ( speed.Length > 1 ) { _fallSpeed = speed.z; _drift = speed.WithZ( 0 ); }
			return false;
		}

		WorldPosition = hull.WorldPosition;
		hull.LocalPosition = Vector3.Zero;
		hull.LocalRotation = Rotation.Identity;
		Velocity = Vector3.Zero;
		return true;
	}
}
