namespace IdTech3;

/// <summary>How a bot behaves once there is someone to fight, from its character file.</summary>
public sealed partial class Bot
{
	const float FightRange = 900;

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
		if ( !_campAgain || !Roam || Order != Q3Order.Free || Match.Mode == Q3Mode.CaptureTheFlag ) return false;
		if ( Health < 70 || !CampWeapons.Any( Has ) || _enemy.IsValid() ) return false;
		float camper = Math.Clamp( Trait( "CHARACTERISTIC_CAMPER", 0 ), 0, 1 );
		if ( Sandbox.Game.Random.Float() > camper * 0.5f ) return false;

		Camping = true;
		_campHealth = Math.Min( Health, 100 );
		_campFor = 8 + 14 * camper;
		Stop();
		return true;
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
		if ( IsProxy || !Alive || !Aggressive || !_nextHear || _enemy.IsValid() || shooter == GameObject ) return;
		if ( Match.Teams && shooter.GetComponent<Bot>() is { } friend && friend.Team == Team ) return;

		var heading = shooter.WorldPosition - WorldPosition;
		var alert = Math.Clamp( Trait( "CHARACTERISTIC_ALERTNESS", 0.5f ), 0, 1 );
		if ( heading.Length > 600 + 900 * alert ) return;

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

		_steps = null;
		if ( _turnAway )
		{
			_side = -_side;
			_turnAway = Sandbox.Game.Random.Float( 0.3f, 1.3f );
		}

		var side = Vector3.Cross( aim.WithZ( 0 ).Normal, Vector3.Up ) * _side;
		var step = side * Speed * (0.4f + skill * 0.5f) * Time.Delta;
		var chest = Origin;
		var wall = Scene.Trace.Ray( chest, chest + side * 32 ).IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile" ).Run();
		var next = WorldPosition + step;
		var floor = Scene.Trace.Ray( next + side * 16 + Vector3.Up * 24, next + side * 16 - Vector3.Up * 32 )
			.IgnoreGameObjectHierarchy( GameObject ).WithoutTags( "trigger", "missile", "npc" ).Run();
		if ( wall.Hit || !floor.Hit || floor.StartedSolid )
		{
			_side = -_side;
			Velocity = Vector3.Zero;
			return;
		}

		next.z = floor.HitPosition.z;
		Velocity = (next - WorldPosition) / Time.Delta;
		WorldPosition = next;
	}
}
