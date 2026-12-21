using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>Something that reacts to being targeted ("target" / "targetname").</summary>
public interface IId3Usable
{
	void Use( GameObject activator );
}

/// <summary>Holds the idTech 3 entity name so triggers and buttons can find their targets.</summary>
[Title( "idTech3 Entity" ), Category( "idTech3" ), Icon( "label" )]
public sealed class Id3Entity : Component
{
	[Property] public string ClassName { get; set; }
	[Property] public string TargetName { get; set; }
	[Property] public string Target { get; set; }

	/// <summary>Use every entity named <paramref name="target"/>.</summary>
	public static void FireTargets( Scene scene, string target, GameObject activator )
	{
		if ( scene is null || string.IsNullOrEmpty( target ) ) return;
		foreach ( var e in scene.GetAllComponents<Id3Entity>() )
		{
			if ( !string.Equals( e.TargetName, target, StringComparison.OrdinalIgnoreCase ) ) continue;
			foreach ( var usable in e.GameObject.Components.GetAll<IId3Usable>() )
				usable.Use( activator );
		}
	}

	public static GameObject FindTarget( Scene scene, string target )
	{
		if ( scene is null || string.IsNullOrEmpty( target ) ) return null;
		return scene.GetAllComponents<Id3Entity>()
			.FirstOrDefault( e => string.Equals( e.TargetName, target, StringComparison.OrdinalIgnoreCase ) )?.GameObject;
	}

	/// <summary>A player or a bot that touched a trigger.</summary>
	public static GameObject ActivatorOf( Collider other )
	{
		if ( !other.IsValid() ) return null;
		if ( other.GameObject.Components.GetInAncestorsOrSelf<PlayerController>() is { } pc ) return pc.GameObject;
		return other.GameObject.Components.GetInAncestorsOrSelf<IQ3Actor>() is { Alive: true } bot ? bot.GameObject : null;
	}

	public static PlayerController PlayerOf( Collider other )
	{
		if ( !other.IsValid() ) return null;
		return other.GameObject.Components.GetInAncestorsOrSelf<PlayerController>();
	}
}

/// <summary>A targeted target_speaker: toggles a looped sound, or plays a one-shot.</summary>
[Title( "idTech3 Speaker" ), Category( "idTech3" ), Icon( "volume_up" )]
public sealed class Speaker : Component, IId3Usable
{
	[Property] public SoundEvent Sound { get; set; }
	[Property] public bool Looped { get; set; }
	[Property] public bool On { get; set; }
	[Property] public bool AtActivator { get; set; }
	/// <summary>A player model's own sound ("falling1.wav" for "*falling1.wav"): whoever set the speaker off sounds it.</summary>
	[Property] public string CharacterSound { get; set; }

	public void Use( GameObject activator )
	{
		if ( !Looped )
		{
			var at = AtActivator && activator.IsValid() ? activator.WorldPosition : WorldPosition;
			if ( !string.IsNullOrEmpty( CharacterSound ) && activator.IsValid() && activator.Components.GetInAncestorsOrSelf<IQ3Actor>() is { } who )
			{
				who.Voice( System.IO.Path.GetFileNameWithoutExtension( CharacterSound ) );
				return;
			}
			if ( Sound is not null ) Sandbox.Sound.Play( Sound, at );
			return;
		}

		if ( GetComponent<SoundPointComponent>() is not { } point ) return;
		On = !On;
		if ( On ) point.StartSound();
		else point.StopSound();
	}
}

public enum LiquidType { Water, Slime, Lava }

/// <summary>Water, slime and lava volumes: buoyancy/drag for players, damage for slime and lava.</summary>
[Title( "idTech3 Liquid" ), Category( "idTech3" ), Icon( "water" )]
public sealed class Liquid : Component, Component.ITriggerListener
{
	[Property] public LiquidType Type { get; set; }

	readonly HashSet<PlayerController> _inside = [];
	readonly HashSet<IQ3Actor> _bots = [];
	TimeSince _damage;

	/// <summary>Per body with its head under: when its air runs out, the next damage time and amount.</summary>
	readonly Dictionary<GameObject, (float AirOut, float Next, int Damage)> _under = new();

	/// <summary>
	/// As P_WorldEffects: a head under the surface has 12 seconds of air, then takes 2 damage a second, 2 more each
	/// time, up to 15. Coming up for air starts the count again.
	/// </summary>
	void Drown()
	{
		var box = GetComponent<Collider>()?.GetWorldBounds();
		if ( box is not { } bounds ) return;
		var bodies = new List<(GameObject Go, Vector3 Head, IEnumerable<IDamageable> Hurt)>();
		foreach ( var bot in _bots ) if ( bot.Alive ) bodies.Add( (bot.GameObject, bot.WorldPosition + Vector3.Up * U( 50 ), new IDamageable[] { bot }) );
		foreach ( var pc in _inside )
			if ( !pc.IsProxy ) bodies.Add( (pc.GameObject, pc.EyePosition, pc.GameObject.Components.GetAll<IDamageable>( FindMode.EverythingInSelfAndAncestors )) );
		var seen = new HashSet<GameObject>();
		foreach ( var (go, head, hurt) in bodies )
		{
			if ( !bounds.Contains( head ) ) continue;
			seen.Add( go );
			if ( !_under.TryGetValue( go, out var state ) ) state = (Time.Now + 12, Time.Now + 12, 2);
			if ( Time.Now >= state.Next )
			{
				foreach ( var d in hurt ) d.OnDamage( new DamageInfo( state.Damage, GameObject, GameObject ) );
				state = (state.AirOut, state.Next + 1, Math.Min( state.Damage + 2, 15 ));
			}
			_under[go] = state;
		}
		foreach ( var go in _under.Keys.Where( k => !seen.Contains( k ) ).ToArray() ) _under.Remove( go );
	}

	void ITriggerListener.OnTriggerEnter( Collider other )
	{
		if ( other.GameObject.Components.GetInAncestorsOrSelf<IQ3Actor>() is { } bot ) _bots.Add( bot );
		if ( Id3Entity.PlayerOf( other ) is { } pc ) _inside.Add( pc );
	}

	void ITriggerListener.OnTriggerExit( Collider other )
	{
		if ( other.GameObject.Components.GetInAncestorsOrSelf<IQ3Actor>() is { } bot ) _bots.Remove( bot );
		if ( Id3Entity.PlayerOf( other ) is { } pc ) _inside.Remove( pc );
	}

	protected override void OnFixedUpdate()
	{
		_inside.RemoveWhere( x => !x.IsValid() );
		// a bot that died or respawned in here never sent a trigger exit: it kept burning wherever it came back
		var box = GetComponent<Collider>()?.GetWorldBounds();
		_bots.RemoveWhere( x => !x.IsValid() || !x.Alive || (box is { } b && !b.Grow( U( 16 ) ).Contains( x.WorldPosition + Vector3.Up * U( 4 ) )) );
		bool hurt = _damage > 1f;
		if ( hurt ) _damage = 0;

		Drown();

		if ( hurt && Type != LiquidType.Water )
		{
			foreach ( var bot in _bots.Where( b => b.Alive ).ToArray() )
				((IDamageable)bot).OnDamage( new DamageInfo( Type == LiquidType.Lava ? 30f : 10f, GameObject, GameObject ) );
		}

		foreach ( var pc in _inside )
		{
			if ( pc.IsProxy || !pc.Body.IsValid() ) continue;
			var body = pc.Body;

			// swimming: cancel most of gravity, add drag, rise while holding jump, sink while ducking
			var v = body.Velocity;
			float gravity = Scene.PhysicsWorld.Gravity.Length;
			v += Vector3.Up * gravity * 0.85f * Time.Delta;
			v *= 1f - MathF.Min( 1f, 3f * Time.Delta );
			if ( Input.Down( "jump" ) ) v.z = MathF.Max( v.z, U( 200 ) );
			else if ( Input.Down( "duck" ) ) v.z = MathF.Min( v.z, U( -150 ) );
			body.Velocity = v;
			pc.PreventGrounding( 0.1f );

			if ( hurt && Type != LiquidType.Water )
			{
				float damage = Type == LiquidType.Lava ? 30f : 10f;
				foreach ( var d in pc.GameObject.Components.GetAll<Component.IDamageable>( FindMode.EverythingInSelfAndAncestors ) )
					d.OnDamage( new DamageInfo( damage, GameObject, GameObject ) );
			}
		}
	}
}

/// <summary>trigger_teleport: sends players to misc_teleporter_dest / target_position.</summary>
[Title( "idTech3 Teleporter" ), Category( "idTech3" ), Icon( "shuffle" )]
public sealed class Teleporter : Component, Component.ITriggerListener
{
	[Property] public Vector3 Destination { get; set; }
	[Property] public float DestinationYaw { get; set; }
	/// <summary>Heard where it arrives.</summary>
	[Property] public SoundEvent Sound { get; set; }
	/// <summary>Heard where it left.</summary>
	[Property] public SoundEvent OutSound { get; set; }

	void ITriggerListener.OnTriggerEnter( Collider other )
	{
		if ( other.IsValid() ) Send( other.GameObject, Destination, DestinationYaw, OutSound, Sound );
	}

	/// <summary>TeleportPlayer: a player or a living bot to <paramref name="destination"/>, facing <paramref name="yaw"/>, leaving at 400.</summary>
	public static void Send( GameObject who, Vector3 destination, float yaw, SoundEvent outSound, SoundEvent inSound )
	{
		if ( !who.IsValid() ) return;
		var pc = who.Components.GetInAncestorsOrSelf<PlayerController>();
		if ( pc is null && who.Components.GetInAncestorsOrSelf<IQ3Actor>() is { Alive: true } npc )
		{
			if ( outSound is not null ) Effects.Emit( outSound, npc.WorldPosition );
			npc.Teleport( destination, yaw );
			if ( inSound is not null ) Effects.Emit( inSound, destination );
			return;
		}
		if ( pc is null || pc.IsProxy ) return;

		var rot = Rotation.FromYaw( yaw );
		if ( outSound is not null ) Effects.Emit( outSound, pc.WorldPosition );
		pc.WorldPosition = destination;
		pc.Transform.ClearInterpolation();
		pc.EyeAngles = new Angles( 0, yaw, 0 );
		if ( pc.Body.IsValid() ) pc.Body.Velocity = rot.Forward * U( 400 );
		if ( inSound is not null ) Effects.Emit( inSound, destination );
	}
}

/// <summary>trigger_push / target_push: launches players towards a target position (jump pads).</summary>
[Title( "idTech3 Jump Pad" ), Category( "idTech3" ), Icon( "keyboard_double_arrow_up" )]
public sealed class JumpPad : Component, Component.ITriggerListener
{
	/// <summary>Apex position. When <see cref="UseTarget"/> is false, <see cref="Velocity"/> is used as is.</summary>
	[Property] public Vector3 Target { get; set; }
	[Property] public bool UseTarget { get; set; } = true;
	[Property] public Vector3 Velocity { get; set; }
	[Property] public SoundEvent Sound { get; set; }

	TimeSince _lastSound;

	/// <summary>AimAtTarget from g_trigger.c, using the scene's gravity.</summary>
	/// <param name="fallGravity">How fast the thrown body really falls: a player on the project's gravity falls slower than the game's, and a throw worked out for the game's would overshoot.</param>
	public Vector3 LaunchVelocity( Vector3 unused = default, float fallGravity = 0 )
	{
		if ( !UseTarget ) return Velocity;
		// the game works it out once, from the middle of the trigger, so every thrown body takes the same flight
		var from = GetComponent<Collider>()?.GetWorldBounds().Center ?? WorldPosition;
		float gravity = fallGravity > 1 ? fallGravity : Q3Scale.Gravity;
		if ( gravity <= 0 ) gravity = 800f;

		float height = Target.z - from.z;
		if ( height <= 0 ) return (Target - from).Normal * U( 400 );
		float time = MathF.Sqrt( height / (0.5f * gravity) );
		if ( time <= 0 ) return Vector3.Zero;

		var horizontal = (Target - from).WithZ( 0 );
		float dist = horizontal.Length;
		var dir = dist > 0.01f ? horizontal / dist : Vector3.Zero;
		var v = dir * (dist / time);
		v.z = time * gravity;
		return v;
	}

	readonly HashSet<Collider> _touching = [];

	/// <summary>Thrown once per visit: a body still inside the trigger on the next tick was thrown again from higher up, and flew past the target.</summary>
	readonly HashSet<Collider> _thrown = [];

	void ITriggerListener.OnTriggerEnter( Collider other ) { _touching.Add( other ); Push( other ); }
	void ITriggerListener.OnTriggerExit( Collider other ) { _touching.Remove( other ); _thrown.Remove( other ); }

	protected override void OnFixedUpdate()
	{
		_touching.RemoveWhere( x => !x.IsValid() );
		_thrown.RemoveWhere( x => !x.IsValid() );
		foreach ( var c in _touching.ToArray() ) Push( c );
	}

	void Push( Collider other )
	{
		if ( !other.IsValid() || !_thrown.Add( other ) ) return;
		Throw( other.GameObject );
	}

	/// <summary>Throws a player or a living bot (a touch, or target_push being used).</summary>
	public void Throw( GameObject who )
	{
		if ( !who.IsValid() ) return;
		if ( who.Components.GetInAncestorsOrSelf<PlayerController>() is null
			&& who.Components.GetInAncestorsOrSelf<IQ3Actor>() is { Alive: true } npc )
		{
			var launch = LaunchVelocity();
			if ( launch.LengthSquared > 1 ) npc.Launch( launch );
			if ( Sound is not null && _lastSound > 0.5f ) { _lastSound = 0; Effects.Emit( Sound, WorldPosition ); }
			return;
		}

		var pc = who.Components.GetInAncestorsOrSelf<PlayerController>();
		if ( pc is null || pc.IsProxy || !pc.Body.IsValid() ) return;

		var velocity = LaunchVelocity( fallGravity: Scene.PhysicsWorld.Gravity.Length * pc.Body.GravityScale );
		if ( velocity.LengthSquared < 1 ) return;
		pc.PreventGrounding( 0.3f );
		pc.Body.Velocity = velocity;

		if ( Sound is not null && _lastSound > 0.5f )
		{
			_lastSound = 0;
			Effects.Emit( Sound, WorldPosition );
		}
	}
}

/// <summary>trigger_multiple / trigger_once: fires its targets when a player enters.</summary>
[Title( "idTech3 Trigger" ), Category( "idTech3" ), Icon( "sensors" )]
public sealed class TriggerRelay : Component, Component.ITriggerListener
{
	[Property] public string Target { get; set; }
	[Property] public float Wait { get; set; } = 0.5f;
	[Property] public bool Once { get; set; }

	TimeSince _last = 100;
	bool _fired;

	readonly HashSet<Collider> _touching = [];

	void ITriggerListener.OnTriggerEnter( Collider other ) { _touching.Add( other ); Touch( other ); }
	void ITriggerListener.OnTriggerExit( Collider other ) => _touching.Remove( other );

	protected override void OnFixedUpdate()
	{
		_touching.RemoveWhere( x => !x.IsValid() );
		foreach ( var c in _touching.ToArray() ) Touch( c );
	}

	void Touch( Collider other )
	{
		if ( Once && _fired ) return;
		if ( _last < Wait ) return;
		if ( Id3Entity.ActivatorOf( other ) is not { } who ) return;
		_last = 0;
		_fired = true;
		Id3Entity.FireTargets( Scene, Target, who );
	}
}
