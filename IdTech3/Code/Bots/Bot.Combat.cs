using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>How a bot behaves once there is someone to fight, from its character file.</summary>
public sealed partial class Bot
{
	static float FightRange => U( 900 );

	Vector3 _lastSeen;
	TimeUntil _turnAway;
	float _side = 1;

	/// <summary>Who it is fighting.</summary>
	public Component Enemy => _enemy.IsValid() ? _enemy : null;

	/// <summary>Standing its ground and dodging instead of walking to an item.</summary>
	public bool Dodging { get; private set; }

	float Accuracy => Math.Clamp( Trait( $"CHARACTERISTIC_AIM_ACCURACY_{_weapon.Class["weapon_".Length..].ToUpperInvariant()}",
		Trait( "CHARACTERISTIC_AIM_ACCURACY", 0.5f ) ), 0, 1 );

	TimeUntil _campFor;
	TimeUntil _campAgain;
	float _campHealth;

	/// <summary>Standing in one place with a good weapon, waiting for someone to come by.</summary>
	public bool Camping { get; private set; }

	/// <summary>Bots may camp (off only for tests that time their walking).</summary>
	public static bool Campers = true;

	static readonly string[] CampWeapons = ["weapon_railgun", "weapon_rocketlauncher", "weapon_lightning", "weapon_plasmagun", "weapon_bfg"];

	/// <summary>
	/// A bot that likes to camp, holding a heavy weapon and in good health, now and then stops and waits. It
	/// gives the spot up when it is hurt, sees an enemy, or has waited long enough.
	/// </summary>
	bool CampNow()
	{
		if ( Camping )
		{
			// over when the time is up, or it is hurt, or someone turns up
			if ( _campFor || !Alive || Health < _campHealth - 1 || _enemy.IsValid() )
			{
				Camping = false;
				_campAgain = 20;
				return false;
			}
			Stop();
			return true;
		}
		if ( !Campers || !_campAgain || !Roam || Order != Q3Order.Free || Match.Mode == Q3Mode.CaptureTheFlag ) return false;
		if ( Health < 70 || !CampWeapons.Any( Has ) || _enemy.IsValid() ) return false;
		float camper = Math.Clamp( Trait( "CHARACTERISTIC_CAMPER", 0 ), 0, 1 );
		if ( Sandbox.Game.Random.Float() > camper * 0.5f ) return false;

		Camping = true;
		_campHealth = Math.Min( Health, 100 );
		_campFor = 8 + 14 * camper;
		Stop();
		return true;
	}

	float _lastZ, _fallSeen;
	bool _screamed;
	TimeUntil _nextScreamLook;

	/// <summary>
	/// Dropping fast with no floor within reach below: the character's falling scream, once per fall. The game's own
	/// maps do this with speakers behind their pits, which play the scream of whoever touches them, so there this stays
	/// quiet; on any other map it is by height, as the add-on for the other game does.
	/// </summary>
	void FallScream()
	{
		float dz = Time.Delta > 0 ? (WorldPosition.z - _lastZ) / Time.Delta : 0;
		_lastZ = WorldPosition.z;
		if ( dz > U( -80 ) ) { _screamed = false; return; }
		if ( _screamed || dz > U( -300 ) || Powered( "item_flight" ) || !_nextScreamLook ) return;
		_nextScreamLook = 0.1f;
		if ( Scene.GetAllComponents<Speaker>().Any( s => s.CharacterSound?.StartsWith( "falling" ) == true ) ) return;
		var below = Scene.Trace.Ray( WorldPosition, WorldPosition + Vector3.Down * U( 400 ) ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "npc", "player", "trigger" ).Run();
		if ( below.Hit ) return;
		_screamed = true;
		Voice( "falling1" );
	}

	/// <summary>Being shot gives the shooter away.</summary>
	void Noticed( GameObject attacker )
	{
		if ( !Aggressive || !attacker.IsValid() || attacker == GameObject || _enemy.IsValid() ) return;
		Component who = attacker.GetComponent<Bot>();
		who ??= attacker.GetComponent<PlayerController>();
		if ( who is null ) return;

		_enemy = who;
		_lastSeen = who.WorldPosition;
		_reacted = Trait( "CHARACTERISTIC_REACTIONTIME", 1 ) * 0.4f;
		_nextLook = 1;
		ChooseWeapon( (who.WorldPosition - WorldPosition).Length );
	}

	TimeUntil _nextHear;

	/// <summary>Where the last noise it paid attention to came from.</summary>
	public Vector3? Noise { get; private set; }

	/// <summary>A shot was fired: an alert bot turns towards it, and a bold one goes to see.</summary>
	public void Hear( GameObject shooter )
	{
		if ( IsProxy || !Alive || !Aggressive || !_nextHear || _enemy.IsValid() || shooter == GameObject || Q3Settings.Unseen( shooter ) ) return;
		if ( Match.Teams && shooter.GetComponent<Bot>() is { } friend && friend.Team == Team ) return;

		var heading = shooter.WorldPosition - WorldPosition;
		var alert = Math.Clamp( Trait( "CHARACTERISTIC_ALERTNESS", 0.5f ), 0, 1 );
		if ( heading.Length > U( 600 + 900 * alert ) ) return;

		_nextHear = 3;
		Noise = shooter.WorldPosition;
		if ( heading.WithZ( 0 ).LengthSquared > 1 ) WorldRotation = Rotation.LookAt( heading.WithZ( 0 ).Normal );

		if ( !Roam || Match.Mode == Q3Mode.CaptureTheFlag || Health < 50 ) return;
		if ( Trait( "CHARACTERISTIC_AGGRESSION", 0.5f ) >= 0.4f ) GoTo( shooter.WorldPosition );
	}

	/// <summary>The enemy slipped out of view: an aggressive bot goes after it.</summary>
	void Chase()
	{
		Dodging = false;
		if ( !Roam || Match.Mode == Q3Mode.CaptureTheFlag || Health < 50 ) return;
		if ( Trait( "CHARACTERISTIC_AGGRESSION", 0.5f ) < 0.4f ) return;
		GoTo( _lastSeen );
	}

	/// <summary>Side to side, without walking off ledges or into walls.</summary>
	void Dodge( Vector3 aim )
	{
		float skill = Math.Clamp( Trait( "CHARACTERISTIC_ATTACK_SKILL", 0.5f ), 0, 1 );
		float distance = (_enemy.WorldPosition - WorldPosition).Length;

		// flag runs and the badly hurt keep moving
		Dodging = skill > 0.3f && Health > 40 && Match.Mode != Q3Mode.CaptureTheFlag && distance < FightRange;
		if ( !Dodging ) return;

		// never in mid-air: a flight off a jump pad or a ledge cut short dropped the bot straight down (into the void
		// on q3dm17), or left it hanging and sliding
		if ( InAir ) { Dodging = false; return; }
		_steps = null;
		if ( _turnAway )
		{
			_side = -_side;
			_turnAway = Sandbox.Game.Random.Float( 0.3f, 1.3f );
		}

		// one way blocked by a wall or an edge: strafe the other way at once (it stood still, flipping, on narrow ledges)
		Vector3 next = default, side = default;
		SceneTraceResult floor = default;
		bool open = false;
		for ( int tries = 0; tries < 2 && !open; tries++ )
		{
			if ( tries > 0 ) _side = -_side;
			side = Vector3.Cross( aim.WithZ( 0 ).Normal, Vector3.Up ) * _side;
			var chest = Origin;
			var wall = Scene.Trace.Ray( chest, chest + side * U( 32 ) ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "playerclip" ).Run();
			next = WorldPosition + side * Speed * (0.4f + skill * 0.5f) * Time.Delta;
			floor = Scene.Trace.Ray( next + side * U( 16 ) + Vector3.Up * U( 24 ), next + side * U( 16 ) - Vector3.Up * U( 32 ) )
				.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "npc" ).Run();
			// only floor a step away counts: a lower floor is a ledge (bots strafed off q3dm1's and fell for ever)
			open = !wall.Hit && floor.Hit && !floor.StartedSolid && MathF.Abs( floor.HitPosition.z - WorldPosition.z ) <= U( 18 );
			// and floor right under the feet at the new spot, not only a little way beyond it (Visor strafed off q3dm1's
			// ledges, standing out over the edge)
			if ( open )
			{
				var under = Scene.Trace.Ray( next + Vector3.Up * U( 24 ), next - Vector3.Up * U( 24 ) )
					.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "npc" ).Run();
				open = under.Hit && !under.StartedSolid && MathF.Abs( under.HitPosition.z - WorldPosition.z ) <= U( 18 );
			}
		}
		if ( !open )
		{
			Velocity = Vector3.Zero;
			return;
		}

		next.z = floor.HitPosition.z;
		Velocity = (next - WorldPosition) / Time.Delta;
		WorldPosition = next;
	}
}
