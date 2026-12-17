namespace IdTech3;

/// <summary>A rocket, grenade, plasma ball or BFG shot in flight.</summary>
[Title( "idTech3 Missile" ), Category( "idTech3" ), Icon( "rocket_launch" )]
public sealed class Missile : Component
{
	const float Gravity = 800, Fuse = 2.5f, Lifetime = 10;

	public Q3Weapon Weapon { get; set; }
	public GameObject Owner { get; set; }
	public Vector3 Velocity { get; set; }
	/// <summary>Damage multiplier of the shooter (quad).</summary>
	public float Scale { get; set; } = 1;
	public string Game { get; set; }

	TimeSince _age;

	protected override void OnStart() => _age = 0;

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || Weapon is null ) return;

		if ( Weapon.Lobbed ) Velocity += Vector3.Down * Gravity * Time.Delta;
		var next = WorldPosition + Velocity * Time.Delta;
		var trace = Scene.Trace.Ray( WorldPosition, next ).WithoutTags( "trigger", "missile" );
		if ( Owner.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( Owner );
		var hit = trace.Run();

		if ( hit.Hit )
		{
			var victim = hit.GameObject?.Components.GetInAncestorsOrSelf<IDamageable>();
			if ( victim is not null || !Weapon.Lobbed )
			{
				Explode( hit.HitPosition - Velocity.Normal * 4, victim );
				return;
			}
			// grenades bounce off the world
			Velocity = Vector3.Reflect( Velocity, hit.Normal ) * 0.65f;
			WorldPosition = hit.HitPosition + hit.Normal * 2;
		}
		else
		{
			WorldPosition = next;
		}

		if ( Velocity.LengthSquared > 1 ) WorldRotation = Rotation.LookAt( Velocity.Normal );
		if ( _age > (Weapon.Lobbed ? Fuse : Lifetime) ) Explode( WorldPosition, null );
	}

	void Explode( Vector3 at, IDamageable direct )
	{
		var attacker = Owner.IsValid() ? Owner : GameObject;
		direct?.OnDamage( new DamageInfo( Weapon.Damage * Scale, attacker, GameObject ) );
		Effects.Explosion( Game, Weapon, at );
		if ( direct is null && Velocity.LengthSquared > 1 )
		{
			var ahead = Velocity.Normal * 24;
			var wall = Scene.Trace.Ray( at - ahead, at + ahead ).WithoutTags( "trigger", "missile", "npc", "player" ).Run();
			if ( wall.Hit && !wall.StartedSolid ) Effects.Mark( Game, Weapon, wall.HitPosition, wall.Normal );
		}

		if ( Weapon.SplashRadius > 0 )
		{
			foreach ( var bot in Scene.GetAllComponents<Bot>().ToArray() )
			{
				if ( (IDamageable)bot == direct || !bot.Alive ) continue;
				var centre = bot.WorldPosition + Vector3.Up * 28;
				float distance = (centre - at).Length;
				if ( distance >= Weapon.SplashRadius ) continue;
				if ( Scene.Trace.Ray( at, centre ).WithoutTags( "trigger", "npc", "missile" ).Run().Hit ) continue;

				float points = Weapon.SplashDamage * Scale * (1 - distance / Weapon.SplashRadius);
				// your own splash hurts half as much
				if ( bot.GameObject == attacker ) points *= 0.5f;
				((IDamageable)bot).OnDamage( new DamageInfo( points, attacker, GameObject ) );
			}
		}

		// players are thrown by blasts too, their own included (rocket jumping)
		if ( Weapon.SplashRadius > 0 )
		{
			foreach ( var player in Scene.GetAllComponents<PlayerController>().ToArray() )
			{
				var centre = player.WorldPosition + Vector3.Up * 36;
				float distance = (centre - at).Length;
				if ( distance >= Weapon.SplashRadius ) continue;
				float points = Weapon.SplashDamage * Scale * (1 - distance / Weapon.SplashRadius);
				Arsenal.Knock( player.GameObject, (centre - at).Normal, points );
				if ( player.GameObject == attacker ) points *= 0.5f;
				player.GameObject.Components.GetInAncestorsOrSelf<IDamageable>()?.OnDamage( new DamageInfo( points, attacker, GameObject ) );
			}
		}

		if ( Weapon.BoomSound is not null && GameData.Find( Game )?.PositionalSound( Weapon.BoomSound ) is { } sound )
			Sandbox.Sound.Play( sound, at );
		GameObject.Destroy();
	}
}
