using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>
/// The game's logic entities that have no brush: target_relay, target_delay, func_timer and trigger_always. Each fires
/// its targets, now, after a delay or on a clock, as g_target.c / g_trigger.c / g_misc.c do.
/// </summary>
[Title( "idTech3 Relay" ), Category( "idTech3" ), Icon( "alt_route" )]
public sealed class Q3Relay : Component, IId3Usable
{
	public enum RelayKind { Relay, Delay, Timer, Always }

	[Property] public RelayKind Kind { get; set; }
	[Property] public string Target { get; set; }
	/// <summary>Seconds before firing (target_delay "delay"/"wait"), or between firings (func_timer "wait").</summary>
	[Property] public float Wait { get; set; }
	/// <summary>Plus or minus this many seconds, at random.</summary>
	[Property] public float Random { get; set; }
	/// <summary>target_relay RANDOM (spawnflags 4): only one of the targets, picked at random.</summary>
	[Property] public bool PickOne { get; set; }
	/// <summary>func_timer START_ON (spawnflags 1).</summary>
	[Property] public bool StartOn { get; set; }

	float _fireAt = -1;
	GameObject _activator;
	bool _started;

	static float Crandom() => Sandbox.Game.Random.Float( -1, 1 );

	public void Use( GameObject activator )
	{
		switch ( Kind )
		{
			case RelayKind.Relay:
				Fire( activator );
				break;
			case RelayKind.Delay:
				// a second use before it fires starts the wait again (one nextthink)
				_activator = activator;
				_fireAt = Time.Now + MathF.Max( 0, Wait + Random * Crandom() );
				break;
			case RelayKind.Timer:
				// using a running timer stops it, a stopped one fires at once and runs
				_activator = activator;
				if ( _fireAt >= 0 ) { _fireAt = -1; break; }
				Tick();
				break;
		}
	}

	void Tick()
	{
		Fire( _activator );
		_fireAt = Time.Now + MathF.Max( 0.05f, Wait + Random * Crandom() );
	}

	void Fire( GameObject activator )
	{
		if ( !PickOne )
		{
			Id3Entity.FireTargets( Scene, Target, activator );
			return;
		}
		var named = Scene.GetAllComponents<Id3Entity>().Where( e => string.Equals( e.TargetName, Target, StringComparison.OrdinalIgnoreCase ) ).ToList();
		if ( named.Count == 0 ) return;
		var pick = named[Sandbox.Game.Random.Int( 0, named.Count - 1 )];
		foreach ( var usable in pick.GameObject.Components.GetAll<IId3Usable>() ) usable.Use( activator );
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;
		if ( !_started )
		{
			_started = true;
			// trigger_always fires 0.3 s into the level, a START_ON timer on the first frame
			if ( Kind == RelayKind.Always ) { _activator = GameObject; _fireAt = Time.Now + 0.3f; }
			if ( Kind == RelayKind.Timer && StartOn ) { _activator = GameObject; _fireAt = Time.Now + 0.05f; }
		}
		// the scene's clock starts again with every load
		if ( _fireAt > Time.Now + 3600 ) _fireAt = Time.Now;
		if ( _fireAt < 0 || Time.Now < _fireAt ) return;

		switch ( Kind )
		{
			case RelayKind.Timer:
				Tick();
				break;
			case RelayKind.Always:
				_fireAt = -1;
				Fire( _activator );
				break;
			default:
				_fireAt = -1;
				Fire( _activator );
				break;
		}
	}
}

/// <summary>
/// The entities that act on whoever set them off: target_give (hands over the items it targets), target_remove_powerups,
/// target_teleporter, target_push and target_print.
/// </summary>
[Title( "idTech3 Target" ), Category( "idTech3" ), Icon( "my_location" )]
public sealed class Q3Target : Component, IId3Usable
{
	public enum TargetKind { Give, RemovePowerups, Teleporter, Push, Print }

	[Property] public TargetKind Kind { get; set; }
	[Property] public string Target { get; set; }
	[Property] public string Message { get; set; }
	/// <summary>target_teleporter: where to, and facing which way.</summary>
	[Property] public Vector3 Destination { get; set; }
	[Property] public float DestinationYaw { get; set; }
	[Property] public SoundEvent Sound { get; set; }

	public void Use( GameObject activator )
	{
		if ( Kind == TargetKind.Print )
		{
			if ( !string.IsNullOrEmpty( Message ) ) Log.Info( $"[q3] {Message.Replace( "\\n", " " )}" );
			return;
		}
		if ( !activator.IsValid() ) return;
		var bot = activator.Components.GetInAncestorsOrSelf<Bot>();
		var player = activator.Components.GetInAncestorsOrSelf<PlayerController>();
		if ( bot is null && player is null ) return;

		switch ( Kind )
		{
			case TargetKind.Give:
				foreach ( var e in Scene.GetAllComponents<Id3Entity>().ToArray() )
				{
					if ( !string.Equals( e.TargetName, Target, StringComparison.OrdinalIgnoreCase ) ) continue;
					e.GetComponent<ItemSpot>()?.GiveTo( activator );
				}
				break;

			case TargetKind.RemovePowerups:
				bot?.RemovePowerups();
				player?.GetComponent<PlayerPowerups>()?.Clear();
				break;

			case TargetKind.Teleporter:
				Teleporter.Send( activator, Destination, DestinationYaw, null, Sound );
				break;

			case TargetKind.Push:
				GetComponent<JumpPad>()?.Throw( activator );
				break;
		}
	}

	static readonly Sandbox.Diagnostics.Logger Log = new( "idTech3" );
}

/// <summary>shooter_rocket, shooter_grenade, shooter_plasma: fires a missile at its target (or along its angles) when used.</summary>
[Title( "idTech3 Shooter" ), Category( "idTech3" ), Icon( "my_location" )]
public sealed class Q3Shooter : Component, IId3Usable
{
	[Property] public string Weapon { get; set; } = "weapon_rocketlauncher";
	[Property] public string Game { get; set; }
	/// <summary>Aimed at this point when set, else along <see cref="Direction"/>.</summary>
	[Property] public Vector3? AimAt { get; set; }
	[Property] public Vector3 Direction { get; set; } = Vector3.Forward;
	/// <summary>InitShooter: sin of the "random" spread angle.</summary>
	[Property] public float Spread { get; set; }

	public void Use( GameObject activator )
	{
		if ( Arsenal.All.FirstOrDefault( w => w.Class == Weapon ) is not { Speed: > 0 } weapon ) return;
		var dir = AimAt is { } at ? (at - WorldPosition).Normal : Direction.Normal;
		// Use_Shooter: a random turn up/right of up to the spread
		var right = Vector3.Cross( dir, Vector3.Up );
		if ( right.LengthSquared < 0.01f ) right = Vector3.Right;
		right = right.Normal;
		var up = Vector3.Cross( right, dir ).Normal;
		dir = (dir + up * Sandbox.Game.Random.Float( -1, 1 ) * Spread + right * Sandbox.Game.Random.Float( -1, 1 ) * Spread).Normal;

		var go = new GameObject( true, "missile" ) { WorldPosition = WorldPosition, WorldRotation = Rotation.LookAt( dir ) };
		go.Tags.Add( "missile" );
		var missile = go.AddComponent<Missile>();
		missile.Weapon = weapon;
		missile.Owner = GameObject;
		missile.Velocity = dir * weapon.Speed;
		missile.Game = Game;
		if ( weapon.Missile is { } path && GameData.Find( Game ) is { } data && data.Fs.Exists( path ) )
			go.AddComponent<ModelRenderer>().Model = Model.Load( data.FileResourcePath( path, ".vmdl" ) );
		missile.Dress();
		Effects.Play( Game, weapon.FireSound, WorldPosition );
	}
}

/// <summary>
/// "notfree" / "notteam": the entity only exists in team games, or only in free-for-all (G_SpawnGEntityFromSpawnVars).
/// Watches the match mode, which can change after the map is loaded, and shows or hides the entity.
/// </summary>
[Title( "idTech3 Game Type Filter" ), Category( "idTech3" ), Icon( "filter_alt" )]
public sealed class Q3GameTypeFilter : Component
{
	[Property] public GameObject Entity { get; set; }
	[Property] public bool NotFree { get; set; }
	[Property] public bool NotTeam { get; set; }

	protected override void OnFixedUpdate()
	{
		if ( !Entity.IsValid() ) return;
		bool teams = Scene.GetAllComponents<Q3Match>().FirstOrDefault()?.Teams ?? false;
		bool wanted = !(NotFree && !teams) && !(NotTeam && teams);
		if ( Entity.Enabled != wanted ) Entity.Enabled = wanted;
	}
}
