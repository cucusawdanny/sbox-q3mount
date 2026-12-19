using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>A rocket, grenade, plasma ball or BFG shot in flight.</summary>
[Title( "idTech3 Missile" ), Category( "idTech3" ), Icon( "rocket_launch" )]
public sealed class Missile : Component
{
	const float Fuse = 2.5f, Lifetime = 10;
	static float Gravity => Q3Scale.Gravity;

	public Q3Weapon Weapon { get; set; }
	public GameObject Owner { get; set; }
	public Vector3 Velocity { get; set; }
	/// <summary>Damage multiplier of the shooter (quad).</summary>
	public float Scale { get; set; } = 1;
	public string Game { get; set; }

	TimeSince _age, _puff;
	SoundHandle _flying;

	protected override void OnStart() => _age = 0;

	/// <summary>Its light, glow and flight sound, which depend on the weapon.</summary>
	public void Dress()
	{
		var (colour, radius) = Weapon.Class switch
		{
			"weapon_rocketlauncher" => (new Color( 1, 0.75f, 0 ), 200f),
			"weapon_plasmagun" => (new Color( 0.6f, 0.6f, 1 ), 120f),
			"weapon_bfg" => (new Color( 0.5f, 1, 0.5f ), 220f),
			_ => (default, 0f)
		};
		if ( radius > 0 )
		{
			var light = GameObject.AddComponent<PointLight>();
			light.LightColor = colour * 1.5f;
			light.Radius = U( radius );
			light.Shadows = false;
		}

		// the plasma ball has no model: it is a spinning glow
		if ( Weapon.Class == "weapon_plasmagun" && GameData.Find( Game ) is { } data && Effects.Picture( data, "sprites/plasmaa", true ) is { } ball )
		{
			var sprite = GameObject.AddComponent<SpriteRenderer>();
			sprite.Sprite = Effects.SpriteOf( ball );
			sprite.Size = U( 22 );
			sprite.Additive = true;
			sprite.Lighting = false;
			sprite.Shadows = false;
		}
	}

	string FlySound => Weapon.Class switch
	{
		"weapon_rocketlauncher" => "sound/weapons/rocket/rockfly.wav",
		"weapon_plasmagun" => "sound/weapons/plasma/lasfly.wav",
		_ => null
	};

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || Weapon is null ) return;

		if ( Weapon.Lobbed ) Velocity += Vector3.Down * Gravity * Time.Delta;
		var next = WorldPosition + Velocity * Time.Delta;
		var trace = Scene.Trace.Ray( WorldPosition, next ).WithoutTags( "trigger", "missile", "playerclip" );
		if ( Owner.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( Owner );
		var hit = trace.Run();

		if ( hit.Hit )
		{
			var victim = hit.GameObject?.Components.GetInAncestorsOrSelf<IDamageable>();
			if ( victim is not null || !Weapon.Lobbed )
			{
				Explode( hit.HitPosition - Velocity.Normal * U( 4 ), victim );
				return;
			}
			// grenades bounce off the world
			Velocity = Vector3.Reflect( Velocity, hit.Normal ) * 0.65f;
			WorldPosition = hit.HitPosition + hit.Normal * U( 2 );
			if ( Velocity.Length > U( 120 ) ) Effects.Play( Game, Sandbox.Game.Random.Int( 0, 1 ) == 0 ? "sound/weapons/grenade/hgrenb1a.wav" : "sound/weapons/grenade/hgrenb2a.wav", WorldPosition );
		}
		else
		{
			WorldPosition = next;
		}

		if ( Velocity.LengthSquared > 1 ) WorldRotation = Rotation.LookAt( Velocity.Normal );
		Trail();
		if ( _age > (Weapon.Lobbed ? Fuse : Lifetime) ) Explode( WorldPosition, null );
	}

	/// <summary>Smoke behind a rocket or grenade, and the hiss of one in the air.</summary>
	void Trail()
	{
		// not right in front of the shooter's eyes
		bool clear = _age > 0.12f;
		if ( clear && Weapon.Class is "weapon_rocketlauncher" or "weapon_grenadelauncher" && _puff > (Weapon.Lobbed ? 0.08f : 0.05f) )
		{
			_puff = 0;
			WeaponFx.Smoke( Game, WorldPosition - Velocity.Normal * U( 14 ), 6, 22, 0.8f, Weapon.Lobbed ? 0.2f : 0.3f, Vector3.Up * 8 );
		}

		if ( FlySound is { } path && (_flying is null || !_flying.IsPlaying) ) _flying = Effects.Play( Game, path, WorldPosition );
		if ( _flying is { IsPlaying: true } ) _flying.Position = WorldPosition;
	}

	void Explode( Vector3 at, IDamageable direct )
	{
		_flying?.Stop();
		var attacker = Owner.IsValid() ? Owner : GameObject;
		direct?.OnDamage( new DamageInfo( Weapon.Damage * Scale, attacker, GameObject ) );
		var surface = Velocity.LengthSquared > 1 ? Scene.Trace.Ray( at - Velocity.Normal * U( 8 ), at + Velocity.Normal * U( 16 ) ).WithoutTags( "player", "trigger" ).Run() : default;
		Effects.Explosion( Game, Weapon, at, surface.Hit ? surface.Normal : default );
		if ( direct is null && Velocity.LengthSquared > 1 )
		{
			var ahead = Velocity.Normal * U( 24 );
			var wall = Scene.Trace.Ray( at - ahead, at + ahead ).WithoutTags( "trigger", "missile", "npc", "player" ).Run();
			if ( wall.Hit && !wall.StartedSolid ) Effects.Mark( Game, Weapon, wall.HitPosition, wall.Normal );
		}

		if ( Weapon.SplashRadius > 0 )
		{
			foreach ( var bot in Registry<Bot>.All )
			{
				if ( (IDamageable)bot == direct || !bot.Alive ) continue;
				var centre = bot.WorldPosition + Vector3.Up * U( 28 );
				float distance = ToBox( bot.WorldPosition, at );
				if ( distance >= Weapon.SplashRadius ) continue;
				if ( Scene.Trace.Ray( at, centre ).WithoutTags( "trigger", "npc", "missile", "playerclip" ).Run().Hit ) continue;

				float points = Weapon.SplashDamage * Scale * (1 - distance / Weapon.SplashRadius);
				// your own splash hurts half as much
				if ( bot.GameObject == attacker ) points *= 0.5f;
				((IDamageable)bot).OnDamage( new DamageInfo( points, attacker, GameObject ) );
			}
		}

		// a lying body can be blown apart too
		if ( Weapon.SplashRadius > 0 )
		{
			foreach ( var corpse in Scene.GetAllComponents<Corpse>().ToArray() )
			{
				if ( (IDamageable)corpse == direct ) continue;
				float distance = (corpse.WorldPosition + Vector3.Down * U( 16 ) - at).Length;
				if ( distance >= Weapon.SplashRadius ) continue;
				((IDamageable)corpse).OnDamage( new DamageInfo( Weapon.SplashDamage * Scale * (1 - distance / Weapon.SplashRadius), attacker, GameObject ) );
			}
		}

		// players are thrown by blasts too, their own included (rocket jumping)
		if ( Weapon.SplashRadius > 0 )
		{
			foreach ( var player in Scene.GetAllComponents<PlayerController>().ToArray() )
			{
				var centre = player.WorldPosition + Vector3.Up * U( 36 );
				float distance = ToBox( player.WorldPosition, at );
				if ( distance >= Weapon.SplashRadius ) continue;
				float points = Weapon.SplashDamage * Scale * (1 - distance / Weapon.SplashRadius);
				Arsenal.Knock( player.GameObject, (centre - at).Normal, points );
				if ( player.GameObject == attacker ) points *= 0.5f;
				player.GameObject.Components.GetInAncestorsOrSelf<IDamageable>()?.OnDamage( new DamageInfo( points, attacker, GameObject ) );
			}
		}

		if ( Weapon.BoomSound is not null && GameData.Find( Game )?.PositionalSound( Weapon.BoomSound ) is { } sound )
			Effects.Emit( sound, at );
		GameObject.Destroy();
	}
	/// <summary>
	/// As G_RadiusDamage: the distance from a blast to the nearest point of a body's box (30 wide, 56 tall from the
	/// feet), not to its middle. From the middle, a rocket at the feet did three quarters of its damage and the plasma
	/// gun's 20 unit splash almost never reached anyone.
	/// </summary>
	internal static float ToBox( Vector3 feet, Vector3 at )
	{
		var min = feet + U( new Vector3( -15, -15, 0 ) );
		var max = feet + U( new Vector3( 15, 15, 56 ) );
		var nearest = new Vector3( Math.Clamp( at.x, min.x, max.x ), Math.Clamp( at.y, min.y, max.y ), Math.Clamp( at.z, min.z, max.z ) );
		return (nearest - at).Length;
	}
}
