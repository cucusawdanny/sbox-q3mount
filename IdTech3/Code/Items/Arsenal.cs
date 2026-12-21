using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>One Quake III weapon. Distances are map units, times seconds.</summary>
public sealed record Q3Weapon( string Class, string Name, string Inventory, string AmmoInventory, float Interval, float Damage )
{
	/// <summary>Shots land at once within this range; 0 for weapons that launch a missile.</summary>
	public float Range { get => _range * Q3Scale.S; init => _range = value; }
	readonly float _range;
	public int Pellets { get; init; } = 1;
	public float Spread { get; init; }
	/// <summary>Missile speed; 0 for instant hits.</summary>
	public float Speed { get => _speed * Q3Scale.S; init => _speed = value; }
	readonly float _speed;
	public float SplashDamage { get; init; }
	public float SplashRadius { get => _splash * Q3Scale.S; init => _splash = value; }
	readonly float _splash;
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
	/// <summary>The folder of a weapon's models under models/weapons2.</summary>
	public static string WeaponFolder( string className ) => className["weapon_".Length..] switch
	{
		"grenadelauncher" => "grenadel",
		"rocketlauncher" => "rocketl",
		"plasmagun" => "plasma",
		var other => other
	};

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

	/// <summary>
	/// The lightning gun: its fire sound plays once as the beam starts and its hum loops while the trigger is held: started once,
	/// kept going by each shot, and cut a moment after the last one.
	/// </summary>
	sealed class Hum { public SoundHandle Handle; public float Until; public Vector3 At; public string Game; }

	static readonly Dictionary<Guid, Hum> Buzz = new();

	static void Buzzing( string game, string sound, GameObject owner, Vector3 at )
	{
		if ( Buzz.TryGetValue( owner.Id, out var held ) )
		{
			held.At = at;
			held.Until = RealTime.Now + 0.15f;
			if ( held.Handle is { IsPlaying: true } ) held.Handle.Position = at;
			return;
		}
		// as in the game: the fire sound once as the beam starts, then the hum loops for as long as the trigger is held
		Effects.Play( game, sound, owner );
		Buzz[owner.Id] = new Hum { Handle = Effects.Play( game, "sound/weapons/lightning/lg_hum.wav", at, loop: true ), Until = RealTime.Now + 0.15f, At = at, Game = game };
		_ = ReleaseBuzz( owner.Id );
	}

	static async Task ReleaseBuzz( Guid id )
	{
		while ( Buzz.TryGetValue( id, out var held ) && RealTime.Now < held.Until )
		{
			// the hum loops seamlessly; it only needs restarting if something cut it
			if ( held.Handle is not { IsPlaying: true } ) held.Handle = Effects.Play( held.Game, "sound/weapons/lightning/lg_hum.wav", held.At, loop: true );
			await Task.Delay( 10 );
		}
		if ( Buzz.Remove( id, out var gone ) && gone.Handle is { IsPlaying: true } ) gone.Handle.Stop( 0.05f );
	}

	/// <summary>Damage shoves: five units a second for each point, as in the game.</summary>
	public static void Knock( GameObject victim, Vector3 direction, float damage )
	{
		if ( victim?.Components.GetInAncestorsOrSelf<PlayerController>() is { IsProxy: false } player && player.Body.IsValid() )
		{
			player.PreventGrounding( 0.1f );
			player.Body.Velocity += direction * U( MathF.Min( damage, 200 ) * 5 );
		}
	}

	/// <summary>One shot of a weapon: bots and players fire through here.</summary>
	public static void Fire( Scene scene, Q3Weapon weapon, GameObject owner, Vector3 eye, Vector3 aim, float scale, string game )
	{
		if ( weapon != Gauntlet )
			foreach ( var listener in Registry<IQ3Actor>.All ) (listener as IQ3Fighter)?.Hear( owner );

		if ( weapon.Class == "weapon_lightning" ) Buzzing( game, weapon.FireSound, owner, eye );
		else Effects.Play( game, weapon.FireSound, owner );
		var muzzle = eye + U( aim * 24 + Vector3.Cross( aim, Vector3.Up ).Normal * 8 + Vector3.Down * 8 );
		if ( weapon.Range != Gauntlet.Range ) Effects.Light( muzzle, WeaponFx.FlashColour( weapon ) * 2, 140, 0.06f );

		// a bot's gun is part of its body model, so its flash is a model of its own for a moment at the muzzle
		if ( weapon.Range != Gauntlet.Range && owner.Components.GetInAncestorsOrSelf<PlayerController>() is null
			&& WeaponParts.Of( game, weapon.Class )?.Flash is { IsError: false } flash )
		{
			var puff = Effects.Make( "muzzle flash", muzzle, 0.05f );
			puff.WorldRotation = Rotation.LookAt( aim );
			puff.AddComponent<ModelRenderer>().Model = flash;
		}

		// brass from the guns that fire it, for whoever is looking through the sights
		if ( weapon.Class is "weapon_machinegun" or "weapon_shotgun" && owner.Components.GetInAncestorsOrSelf<PlayerController>() is not null )
		{
			var right = Vector3.Cross( aim, Vector3.Up ).Normal;
			WeaponFx.Shell( game, weapon, eye + U( aim * 14 + right * 6 + Vector3.Down * 4 ), right, Vector3.Up );
		}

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
			missile.Dress();
			return;
		}

		for ( int i = 0; i < weapon.Pellets; i++ )
		{
			var direction = (aim + Vector3.Random * weapon.Spread).Normal;
			var hit = scene.Trace.Ray( eye, eye + direction * weapon.Range ).IgnoreGameObjectHierarchy( owner ).WithoutTags( "trigger", "missile", "playerclip" ).Run();
			var end = hit.Hit ? hit.HitPosition : eye + direction * weapon.Range;
			switch ( weapon.Class )
			{
				case "weapon_railgun":
				{
					// railCore: railcorethin_mono added on in the shooter's colour, scrolling, fading over the trail time
					var core = Effects.Beam( game, "gfx/misc/railcorethin_mono", muzzle, end, new Color( 1, 0.1f, 0.05f ), 24, Q3Settings.RailTime / 1000 );
					var fx = core.GetComponent<Q3Effect>();
					fx.Fade = 1;
					fx.Scroll = -1;
					// no spiral: the game's default (cg_oldRail 1) draws the core alone
				}
					break;
				case "weapon_lightning":
				{
					// lightningBolt: two untinted layers of lightning3, each scrolling and flickering at its own rate, 8 wide (RB_SurfaceLightningBolt)
					// DoRailCore lays one picture over 256 units, tcMod scale 2 and 1.3 make it 128 and about 197: a jagged
					// bolt (once stretched over 512 and 768, it read as a smooth thin streak)
					// the game draws four crossed strips of each layer, so the bolt's middle adds up to white: brighter
					// layers, a little narrower (one strip facing the camera showed the whole wiggle)
					var hot = new Color( 2.2f, 2.2f, 2.2f );
					var a = Effects.Beam( game, "gfx/misc/lightning3", muzzle, end, hot, 4, 0.06f, 16 * 8 / 4f ).GetComponent<Q3Effect>();
					a.Scroll = -5;
					a.Flicker = new Vector3( 1, 0.5f, 7.1f );
					var b = Effects.Beam( game, "gfx/misc/lightning3", muzzle, end, hot, 4, 0.06f, 24.6f * 8 / 4f ).GetComponent<Q3Effect>();
					b.Scroll = 7.2f;
					b.Flicker = new Vector3( 1, 0.8f, 8.1f );
					// the game draws the bolt additive and overbright, so it blooms: a soft blue halo along it, and the
					// lightning flash's light at the muzzle (weaponInfo flashDlightColor 0.6 0.6 1)
					Effects.Light( muzzle, new Color( 0.6f, 0.6f, 1 ) * 2, 200, 0.06f );
				}
					break;
				// CG_Bullet: four shots in ten draw a tracer (cg_tracerChance 0.4), a 100 unit streak of gfx/misc/tracer, one
				// unit wide, at a random point on the way, for one frame; the shotgun's pellets draw none
				case "weapon_machinegun" when Sandbox.Game.Random.Float() < 0.4f && (end - muzzle).Length > U( 100 ):
				{
					var along = (end - muzzle).Normal;
					var from = muzzle + along * Sandbox.Game.Random.Float( 0, (end - muzzle).Length - U( 100 ) );
					Effects.Beam( game, "gfx/misc/tracer2", from, from + along * U( 100 ), Color.White, 1, 0.02f, 100 );
				}
					break;
			}

			// a spark, puff or ring where it lands; a shotgun's eleven pellets only make a few
			if ( hit.Hit && weapon != Gauntlet ) WeaponFx.Impact( game, weapon, hit.HitPosition, hit.Normal, i < 3 );

			var victim = hit.GameObject?.Components.GetInAncestorsOrSelf<Component.IDamageable>();
			if ( victim is null )
			{
				// doors and lifts move away from a mark, so only the world keeps one
				if ( hit.Hit && hit.GameObject?.Components.GetInAncestorsOrSelf<Mover>() is null ) Effects.Mark( game, weapon, hit.HitPosition, hit.Normal );
				continue;
			}
			Knock( hit.GameObject, direction, weapon.Damage * scale );
			victim.OnDamage( new DamageInfo( weapon.Damage * scale, owner, owner ) );
			if ( weapon.Class == "weapon_railgun" ) owner.GetComponent<IQ3Fighter>()?.RailHit();
		}
	}
}
