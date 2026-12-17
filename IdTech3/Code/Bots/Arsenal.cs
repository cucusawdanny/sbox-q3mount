namespace IdTech3;

/// <summary>One Quake III weapon. Distances are map units, times seconds.</summary>
public sealed record Q3Weapon( string Class, string Name, string Inventory, string AmmoInventory, float Interval, float Damage )
{
	/// <summary>Shots land at once within this range; 0 for weapons that launch a missile.</summary>
	public float Range { get; init; }
	public int Pellets { get; init; } = 1;
	public float Spread { get; init; }
	/// <summary>Missile speed; 0 for instant hits.</summary>
	public float Speed { get; init; }
	public float SplashDamage { get; init; }
	public float SplashRadius { get; init; }
	/// <summary>Grenades fall, bounce and go off on a fuse.</summary>
	public bool Lobbed { get; init; }
	public string Missile { get; init; }
	public string FireSound { get; init; }
	public string BoomSound { get; init; }
	/// <summary>Ammo that comes with the weapon, and in one box of it.</summary>
	public int Loaded { get; init; }
	public int Box { get; init; }
	public string AmmoClass { get; init; }
}

public static class Arsenal
{
	const string Explosion = "sound/weapons/rocket/rocklx1a.wav";

	public static readonly Q3Weapon Gauntlet = new( "weapon_gauntlet", "Gauntlet", "INVENTORY_GAUNTLET", null, 0.4f, 50 )
	{ Range = 48, FireSound = "sound/weapons/melee/fstatck.wav" };

	public static readonly Q3Weapon Machinegun = new( "weapon_machinegun", "Machinegun", "INVENTORY_MACHINEGUN", "INVENTORY_BULLETS", 0.1f, 7 )
	{ Range = 8192, Spread = 200f / 8192f, FireSound = "sound/weapons/machinegun/machgf1b.wav", Loaded = 100, Box = 50, AmmoClass = "ammo_bullets" };

	public static readonly IReadOnlyList<Q3Weapon> All =
	[
		Gauntlet,
		Machinegun,
		new( "weapon_shotgun", "Shotgun", "INVENTORY_SHOTGUN", "INVENTORY_SHELLS", 1f, 10 )
		{ Range = 8192, Pellets = 11, Spread = 700f / 8192f, FireSound = "sound/weapons/shotgun/sshotf1b.wav", Loaded = 10, Box = 10, AmmoClass = "ammo_shells" },
		new( "weapon_grenadelauncher", "Grenade Launcher", "INVENTORY_GRENADELAUNCHER", "INVENTORY_GRENADES", 0.8f, 100 )
		{ Speed = 700, Lobbed = true, SplashDamage = 100, SplashRadius = 150, Missile = "models/ammo/grenade1.md3",
			FireSound = "sound/weapons/grenade/grenlf1a.wav", BoomSound = Explosion, Loaded = 10, Box = 5, AmmoClass = "ammo_grenades" },
		new( "weapon_rocketlauncher", "Rocket Launcher", "INVENTORY_ROCKETLAUNCHER", "INVENTORY_ROCKETS", 0.8f, 100 )
		{ Speed = 900, SplashDamage = 100, SplashRadius = 120, Missile = "models/ammo/rocket/rocket.md3",
			FireSound = "sound/weapons/rocket/rocklf1a.wav", BoomSound = Explosion, Loaded = 10, Box = 5, AmmoClass = "ammo_rockets" },
		new( "weapon_lightning", "Lightning Gun", "INVENTORY_LIGHTNING", "INVENTORY_LIGHTNINGAMMO", 0.05f, 8 )
		{ Range = 768, FireSound = "sound/weapons/lightning/lg_fire.wav", Loaded = 100, Box = 60, AmmoClass = "ammo_lightning" },
		new( "weapon_railgun", "Railgun", "INVENTORY_RAILGUN", "INVENTORY_SLUGS", 1.5f, 100 )
		{ Range = 8192, FireSound = "sound/weapons/railgun/railgf1a.wav", Loaded = 10, Box = 10, AmmoClass = "ammo_slugs" },
		new( "weapon_plasmagun", "Plasma Gun", "INVENTORY_PLASMAGUN", "INVENTORY_CELLS", 0.1f, 20 )
		{ Speed = 2000, SplashDamage = 15, SplashRadius = 20, FireSound = "sound/weapons/plasma/hyprbf1a.wav",
			BoomSound = "sound/weapons/plasma/plasmx1a.wav", Loaded = 50, Box = 30, AmmoClass = "ammo_cells" },
		new( "weapon_bfg", "BFG10K", "INVENTORY_BFG10K", "INVENTORY_BFGAMMO", 0.2f, 100 )
		{ Speed = 2000, SplashDamage = 100, SplashRadius = 120, Missile = "models/weaphits/bfg.md3",
			FireSound = "sound/weapons/bfg/bfg_fire.wav", BoomSound = Explosion, Loaded = 20, Box = 15, AmmoClass = "ammo_bfg" },
	];

	static readonly Dictionary<(string, string), SoundEvent> Sounds = new();

	static void Play( string game, string path, Vector3 at )
	{
		if ( path is null ) return;
		if ( !Sounds.TryGetValue( (game, path), out var sound ) || !sound.IsValid() )
			Sounds[(game, path)] = sound = GameData.Find( game )?.PositionalSound( path );
		if ( sound is not null ) Sandbox.Sound.Play( sound, at );
	}

	/// <summary>Damage shoves: five units a second for each point, as in the game.</summary>
	public static void Knock( GameObject victim, Vector3 direction, float damage )
	{
		if ( victim?.Components.GetInAncestorsOrSelf<PlayerController>() is { IsProxy: false } player && player.Body.IsValid() )
		{
			player.PreventGrounding( 0.1f );
			player.Body.Velocity += direction * MathF.Min( damage, 200 ) * 5;
		}
	}

	/// <summary>One shot of a weapon: bots and players fire through here.</summary>
	public static void Fire( Scene scene, Q3Weapon weapon, GameObject owner, Vector3 eye, Vector3 aim, float scale, string game )
	{
		if ( weapon != Gauntlet )
			foreach ( var listener in scene.GetAllComponents<Bot>() ) listener.Hear( owner );

		Play( game, weapon.FireSound, eye );
		var muzzle = eye + aim * 24 + Vector3.Down * 6;
		if ( weapon.Range != Gauntlet.Range ) Effects.Light( muzzle, new Color( 1, 0.75f, 0.4f ) * 2, 140, 0.06f );

		if ( weapon.Speed > 0 )
		{
			var go = new GameObject( true, "missile" ) { WorldPosition = eye, WorldRotation = Rotation.LookAt( aim ) };
			go.Tags.Add( "missile" );
			var missile = go.AddComponent<Missile>();
			missile.Weapon = weapon;
			missile.Owner = owner;
			missile.Velocity = aim * weapon.Speed;
			missile.Scale = scale;
			missile.Game = game;
			if ( weapon.Missile is { } path && GameData.Find( game ) is { } data && data.Fs.Exists( path ) )
				go.AddComponent<ModelRenderer>().Model = Model.Load( data.FileResourcePath( path, ".vmdl" ) );
			return;
		}

		for ( int i = 0; i < weapon.Pellets; i++ )
		{
			var direction = (aim + Vector3.Random * weapon.Spread).Normal;
			var hit = scene.Trace.Ray( eye, eye + direction * weapon.Range ).IgnoreGameObjectHierarchy( owner ).WithoutTags( "trigger", "missile" ).Run();
			var end = hit.Hit ? hit.HitPosition : eye + direction * weapon.Range;
			switch ( weapon.Class )
			{
				case "weapon_railgun":
					Effects.Beam( muzzle, end, new Color( 0.3f, 1, 0.4f ), 4, 0.6f );
					break;
				case "weapon_lightning":
					Effects.Beam( muzzle, end, new Color( 0.5f, 0.6f, 1 ), 3, 0.06f );
					break;
				case "weapon_machinegun" or "weapon_shotgun":
					Effects.Beam( muzzle, end, new Color( 1, 0.8f, 0.4f ) * 0.5f, 0.6f, 0.05f );
					break;
			}

			var victim = hit.GameObject?.Components.GetInAncestorsOrSelf<Component.IDamageable>();
			if ( victim is null )
			{
				// doors and lifts move away from a mark, so only the world keeps one
				if ( hit.Hit && hit.GameObject?.Components.GetInAncestorsOrSelf<Mover>() is null ) Effects.Mark( game, weapon, hit.HitPosition, hit.Normal );
				continue;
			}
			Knock( hit.GameObject, direction, weapon.Damage * scale );
			victim.OnDamage( new DamageInfo( weapon.Damage * scale, owner, owner ) );
			if ( weapon.Class == "weapon_railgun" ) owner.GetComponent<Bot>()?.RailHit();
		}
	}
}
