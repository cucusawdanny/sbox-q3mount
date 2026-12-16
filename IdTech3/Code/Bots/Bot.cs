using IdTech3.Formats;

namespace IdTech3;

/// <summary>Marks where an item sits on the map.</summary>
[Title( "idTech3 Item Spot" ), Category( "idTech3" ), Icon( "inventory_2" )]
public sealed class ItemSpot : Component
{
	[Property] public string ClassName { get; set; }
}

/// <summary>Added to maps that ship a navigation file, so bots can find it.</summary>
[Title( "idTech3 Bot Map" ), Category( "idTech3" ), Icon( "map" )]
public sealed class BotMap : Component
{
	[Property] public string Game { get; set; }
	[Property] public string NavigationFile { get; set; }

	AasFile _aas;

	public AasFile Navigation => _aas ??= !string.IsNullOrEmpty( NavigationFile ) && GameData.Find( Game ) is { } game
		? AasFile.Load( game.Read( NavigationFile ) ) : null;

	/// <summary>Use the generated navigation mesh even when the map has an .aas file.</summary>
	[Property] public bool ForceNavMesh { get; set; }

	Task<bool> _mesh;
	NavMeshRouter _meshRouter;

	/// <summary>The router for this map. Null while the navigation mesh is still being generated.</summary>
	public IBotRouter Router()
	{
		if ( !ForceNavMesh && Navigation is { } aas ) return new AasRouter( aas );

		if ( _mesh is null )
		{
			var mesh = Scene.NavMesh;
			mesh.IsEnabled = true;
			mesh.AgentRadius = 15;
			mesh.AgentHeight = 56;
			mesh.AgentStepSize = 18;
			mesh.AgentMaxSlope = 46;
			mesh.GenerateLinks = true;

			// doors open for bots, so they must not cut the mesh in two
			foreach ( var door in Scene.GetAllComponents<Mover>().Where( m => m.Kind != MoverKind.Plat ) ) door.GameObject.Tags.Add( "nav_ignore" );
			mesh.ExcludedBodies.Add( "nav_ignore" );
			mesh.AgentMaxDrop = 512;
			mesh.AgentMaxJumpHeight = 48;
			mesh.AgentMaxJumpDistance = 128;
			_mesh = mesh.Generate( Scene.PhysicsWorld );
		}
		return _mesh.IsCompleted ? _meshRouter ??= new NavMeshRouter( Scene ) : null;
	}
}

/// <summary>
/// A bot that roams between items over the map's own navigation file. Moves by itself
/// (no physics); it does not fight yet, and does not ride platforms.
/// </summary>
[Title( "idTech3 Bot" ), Category( "idTech3" ), Icon( "smart_toy" )]
public sealed class Bot : Component, Component.IDamageable
{
	const float Speed = 320;
	/// <summary>A player origin is this far above the feet.</summary>
	public const float OriginHeight = 24;

	[Property] public string Game { get; set; }
	[Property] public string Script { get; set; }
	[Property] public float Health { get; set; } = 125;

	// Quake 3 machinegun: 7 damage, ten shots a second, spread 200 over a range of 8192
	const float ShotDamage = 7, ShotInterval = 0.1f, ShotSpread = 200f / 8192f, SightRange = 1500;
	const float RespawnDelay = 3;

	/// <summary>Frags this bot has scored.</summary>
	[Property] public int Score { get; set; }

	/// <summary>Pick items to walk to when it has nothing else to do.</summary>
	[Property] public bool Roam { get; set; } = true;

	/// <summary>Shoot whatever it can see.</summary>
	[Property] public bool Aggressive { get; set; } = true;

	public bool Alive => !_dead;

	/// <summary>True while it still has a route to walk.</summary>
	public bool Travelling => _steps is not null;

	/// <summary>Walk to a place (feet or item position). Returns the expected seconds, or null if there is no route.</summary>
	public float? GoTo( Vector3 target )
	{
		_planner ??= CreatePlanner();
		Settle();
		if ( _router?.Route( Origin, target ) is not { } path ) return null;
		_steps = path.Steps;
		_goal = -1;
		_step = 0;
		_progress = 0;
		_from = Origin;
		return path.Seconds;
	}

	BotPlanner _planner;
	IBotRouter _router;
	Component _enemy;
	TimeUntil _nextShot, _nextLook, _respawn;
	bool _dead;
	SoundEvent _shot;
	List<BotStep> _steps;
	int _step, _goal;
	Vector3 _from;
	float _progress;
	TimeUntil _think;

	Vector3 Origin
	{
		get => WorldPosition + Vector3.Up * OriginHeight;
		set => WorldPosition = value - Vector3.Up * OriginHeight;
	}

	void IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( IsProxy || _dead ) return;
		Health -= damage.Damage;
		if ( Health > 0 ) return;

		if ( damage.Attacker?.GetComponent<Bot>() is { } killer && killer != this ) killer.Score++;
		_dead = true;
		_respawn = RespawnDelay;
		_enemy = null;
		_steps = null;
		SetShown( false );
	}

	void SetShown( bool shown )
	{
		foreach ( var child in GameObject.Children )
			child.Enabled = shown;
	}

	void Respawn()
	{
		var spawns = Scene.GetAllComponents<SpawnPoint>().ToArray();
		if ( spawns.Length > 0 ) WorldPosition = Sandbox.Game.Random.FromArray( spawns ).WorldPosition;
		Transform.ClearInterpolation();
		Health = 125;
		_dead = false;
		_planner = null;
		SetShown( true );
	}

	/// <summary>The closest living bot or player in plain view.</summary>
	Component FindEnemy()
	{
		var eye = Origin + Vector3.Up * 26;
		return Scene.GetAllComponents<Bot>().Where( b => b != this && !b._dead ).Cast<Component>()
			.Concat( Scene.GetAllComponents<PlayerController>() )
			.Where( c => (c.WorldPosition - WorldPosition).Length < SightRange )
			.OrderBy( c => (c.WorldPosition - WorldPosition).LengthSquared )
			.FirstOrDefault( c =>
			{
				var tr = Scene.Trace.Ray( eye, c.WorldPosition + Vector3.Up * 40 ).IgnoreGameObjectHierarchy( GameObject ).Run();
				return !tr.Hit || (tr.GameObject.IsValid() && tr.GameObject.Root == c.GameObject.Root);
			} );
	}

	void Fight()
	{
		if ( _nextLook )
		{
			_nextLook = 0.3f;
			_enemy = FindEnemy();
		}
		if ( !_enemy.IsValid() || _enemy is Bot { _dead: true } ) return;

		var eye = Origin + Vector3.Up * 26;
		var aim = (_enemy.WorldPosition + Vector3.Up * 36 - eye).Normal;
		WorldRotation = Rotation.LookAt( aim.WithZ( 0 ).Normal );
		if ( !_nextShot ) return;
		_nextShot = ShotInterval;

		var direction = (aim + Vector3.Random * ShotSpread * 3).Normal;
		var hit = Scene.Trace.Ray( eye, eye + direction * 8192 ).IgnoreGameObjectHierarchy( GameObject ).Run();
		GetComponent<BotAnimator>()?.Attack();
		_shot ??= GameData.Find( Game )?.PositionalSound( "sound/weapons/machinegun/machgf1b.wav" );
		if ( _shot is not null ) Sandbox.Sound.Play( _shot, eye );

		var victim = hit.GameObject?.Components.GetInAncestorsOrSelf<IDamageable>();
		victim?.OnDamage( new DamageInfo( ShotDamage, GameObject, GameObject ) );
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;

		if ( _dead )
		{
			if ( _respawn ) Respawn();
			return;
		}

		if ( _steps is null )
		{
			if ( Aggressive ) Fight();
			if ( !Roam || !_think ) return;
			_think = 1;
			Plan();
			return;
		}

		Move( Time.Delta );
		if ( Aggressive ) Fight();
	}

	void Plan()
	{
		_planner ??= CreatePlanner();

		Settle();
		if ( _planner?.Choose( Origin, Time.Now ) is not { } choice ) return;
		(_goal, _steps) = choice;
		_step = 0;
		_progress = 0;
		_from = Origin;
	}

	/// <summary>Spawned in the air: stand on whatever is below first.</summary>
	void Settle()
	{
		var floor = Scene.Trace.Ray( Origin, Origin + Vector3.Down * 4096 ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( floor.Hit && !floor.StartedSolid ) Origin = floor.HitPosition + Vector3.Up * OriginHeight;
	}

	BotPlanner CreatePlanner()
	{
		var map = Scene.GetAllComponents<BotMap>().FirstOrDefault();
		var game = GameData.Find( Game );
		if ( (_router = map?.Router()) is null || game is null ) return null;

		var character = BotFileReader.Load( game.Fs.ReadText, Script );
		if ( character is null || !character.Constants.TryGetValue( "CHARACTERISTIC_ITEMWEIGHTS", out var key ) ) return null;
		var file = character.Skills.Values.Select( s => s.GetValueOrDefault( (int)key ) ).FirstOrDefault( v => v is not null );
		var weights = file is null ? null : BotFileReader.Load( game.Fs.ReadText, $"botfiles/{file}" );
		var items = BotFileReader.Load( game.Fs.ReadText, "botfiles/items.c" );
		if ( weights is null || items is null ) return null;

		var goals = Scene.GetAllComponents<ItemSpot>().Select( s => new BotGoal( s.ClassName, s.WorldPosition ) ).ToList();
		return new BotPlanner( _router, goals, weights, items );
	}

	TimeSince _blocked;
	bool _waiting;

	/// <summary>A closed door is in the way: stand until it opens, but not for ever.</summary>
	bool DoorAhead()
	{
		var heading = (_steps[_step].To - _from).WithZ( 0 );
		if ( heading.LengthSquared < 1 ) return false;

		var from = Origin + Vector3.Up * 16;
		var tr = Scene.Trace.Ray( from, from + heading.Normal * 32 ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !tr.Hit || tr.GameObject?.Components.GetInAncestorsOrSelf<Mover>() is not { } door )
		{
			_waiting = false;
			return false;
		}

		if ( !_waiting ) _blocked = 0;
		_waiting = true;
		// a shot or a touch opens most doors
		door.Touched( GameObject );
		return _blocked < 3;
	}

	/// <summary>Walk the route for this long, spilling into the following steps.</summary>
	void Move( float delta )
	{
		if ( DoorAhead() ) return;

		while ( _steps is not null && delta >= 0 )
		{
			var step = _steps[_step];
			var span = step.To - _from;
			bool airborne = step.Travel is AasTravel.Jump or AasTravel.JumpPad or AasTravel.WalkOffLedge
				or AasTravel.BarrierJump or AasTravel.WaterJump;

			float duration = step.Travel switch
			{
				AasTravel.Teleport => 0,
				_ when airborne => MathF.Max( 0.3f, step.Time / 100f ),
				_ => span.Length / Speed
			};

			float needed = (1 - _progress) * duration;
			var heading = span.WithZ( 0 );
			if ( heading.LengthSquared > 1 ) WorldRotation = Rotation.LookAt( heading.Normal );

			if ( delta < needed )
			{
				_progress += delta / duration;
				var position = _from + span * _progress;
				if ( airborne )
				{
					float apex = step.Travel == AasTravel.JumpPad ? 96 : step.Travel == AasTravel.WalkOffLedge ? 0 : 40;
					position += Vector3.Up * (apex * 4 * _progress * (1 - _progress));
				}
				else if ( step.Travel is AasTravel.Walk or AasTravel.Crouch )
				{
					// stay on stairs and slopes between the route's points
					var ground = Scene.Trace.Ray( position + Vector3.Up * 20, position - Vector3.Up * 64 )
						.IgnoreGameObjectHierarchy( GameObject ).Run();
					if ( ground.Hit && !ground.StartedSolid ) position.z = ground.HitPosition.z + OriginHeight;
				}
				Origin = position;
				return;
			}

			delta -= needed;
			Origin = step.To;
			if ( step.Travel == AasTravel.Teleport ) Transform.ClearInterpolation();
			_from = step.To;
			_progress = 0;
			if ( ++_step < _steps.Count ) continue;

			if ( _goal >= 0 ) _planner.Take( _goal, Time.Now );
			_steps = null;
			_think = 0;
		}
	}
}

/// <summary>Items turn and float, as they do in the game.</summary>
[Title( "idTech3 Item Bob" ), Category( "idTech3" ), Icon( "autorenew" )]
public sealed class ItemBob : Component
{
	protected override void OnUpdate()
	{
		LocalPosition = Vector3.Up * (4 + MathF.Sin( Time.Now * 3 ) * 4);
		LocalRotation = Rotation.FromYaw( Time.Now * 90 % 360 );
	}
}
