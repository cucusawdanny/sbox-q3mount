namespace IdTech3;

/// <summary>A Quake III weapon in a player's hands, with the game's own numbers, sounds and models.</summary>
[Title( "idTech3 Weapon" ), Category( "idTech3" ), Icon( "rocket" )]
public sealed class Q3PlayerWeapon : BaseCombatWeapon
{
	[Property] public string ClassName { get; set; }
	[Property] public string Game { get; set; }

	/// <summary>Ammo held for this weapon.</summary>
	[Property, Sync] public int Rounds { get; set; }

	GameObject _view, _flash, _barrel;
	ViewParts _parts;
	TimeSince _fired = 10, _raised, _dry = 10;
	float _kick, _spin;
	SoundHandle _hum;

	public Q3Weapon Weapon => Arsenal.All.FirstOrDefault( w => w.Class == ClassName );

	public override bool CanPrimaryAttack()
	{
		if ( Weapon is not { } w ) return false;
		if ( w.AmmoInventory is null || Rounds > 0 ) return true;

		// click of an empty gun
		if ( _dry > 0.5f && !IsProxy )
		{
			_dry = 0;
			Effects.Play( Game, "sound/weapons/noammo.wav", WorldPosition );
		}
		return false;
	}

	public override void PrimaryAttack()
	{
		if ( Weapon is not { } weapon || !CanPrimaryAttack() ) return;

		SetNextPrimaryFire( weapon.Interval );
		if ( weapon.AmmoInventory is not null ) Rounds--;
		var aim = AimRay;
		var shooter = Holder?.GameObject ?? GameObject.Root;
		_fired = 0;
		_kick = weapon.Class is "weapon_gauntlet" or "weapon_lightning" ? 0.25f : 1;
		Arsenal.Fire( Scene, weapon, shooter, aim.Position, aim.Forward, 1, Game );
		if ( weapon.AmmoInventory is not null && Rounds <= 0 ) SwitchAway();
	}

	/// <summary>Out of ammunition: take up the best weapon that still has some, as the game does.</summary>
	void SwitchAway()
	{
		if ( Holder?.GameObject.GetComponent<BaseInventoryComponent>() is not { } inventory ) return;
		var next = inventory.Items.OfType<Q3PlayerWeapon>()
			.Where( w => w != this && (w.Weapon?.AmmoInventory is null || w.Rounds > 0) )
			.OrderByDescending( w => w.Weapon.AmmoInventory is not null ? Array.IndexOf( Arsenal.All.ToArray(), w.Weapon ) : -1 )
			.FirstOrDefault();
		if ( next is not null ) inventory.Switch( next, false );
	}

	/// <summary>A second copy of a weapon is just its ammunition.</summary>
	protected override bool OnAdding( BaseInventoryComponent inventory )
	{
		var held = inventory.Items.OfType<Q3PlayerWeapon>().FirstOrDefault( w => w != this && w.ClassName == ClassName );
		if ( held is null ) return base.OnAdding( inventory );

		held.Rounds = Math.Min( 200, held.Rounds + Math.Max( Rounds, Weapon?.Loaded ?? 0 ) );
		GameObject.Destroy();
		return false;
	}

	/// <summary>Where the muzzle flash and the spinning barrel sit on a weapon model, read once from its tags.</summary>
	sealed record ViewParts( Model Flash, Model Barrel, Vector3 FlashAt, Vector3 BarrelAt, Vector3 HandAt, Rotation HandRot );

	static readonly Dictionary<(string, string), ViewParts> Parts = new();

	static ViewParts PartsOf( string game, string className )
	{
		if ( Parts.TryGetValue( (game, className), out var known ) ) return known;
		Parts[(game, className)] = null;
		if ( GameData.Find( game ) is not { } data ) return null;

		var folder = Bot.WeaponFolder( className );
		var body = $"models/weapons2/{folder}/{folder}.md3";
		if ( !data.Fs.Exists( body ) ) return null;

		Model Load( string suffix ) => data.Fs.Exists( $"models/weapons2/{folder}/{folder}{suffix}.md3" )
			? Model.Load( data.ResourcePath( $"models/weapons2/{folder}/{folder}{suffix}.md3", ".vmdl" ) ) : null;
		var tags = Formats.Md3.Load( data.Read( body ), body );

		// the game holds the gun where its hands model says, measured from the eye
		var handFile = $"models/weapons2/{folder}/{folder}_hand.md3";
		var hand = data.Fs.Exists( handFile ) ? Formats.Md3.Load( data.Read( handFile ), handFile ).FindTag( "tag_weapon" ) : null;
		var handAt = hand?.Origin ?? new Vector3( 14, -6, -10 );
		var handRot = hand is { } h ? Rotation.LookAt( h.Axis.Forward, h.Axis.Up ) : Rotation.Identity;
		var parts = new ViewParts( Load( "_flash" ), Load( "_barrel" ),
			tags.FindTag( "tag_flash" )?.Origin ?? new Vector3( 30, 0, 0 ), tags.FindTag( "tag_barrel" )?.Origin ?? default, handAt, handRot );
		return Parts[(game, className)] = parts;
	}

	static GameObject Attach( GameObject parent, Model model, string name )
	{
		var part = new GameObject( parent, true, name ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		if ( model is not null && !model.IsError ) part.AddComponent<ModelRenderer>().Model = model;
		return part;
	}

	/// <summary>Weapons whose idle sound the game loops while they are held.</summary>
	string HumSound => ClassName switch
	{
		"weapon_lightning" => "sound/weapons/lightning/lg_hum.wav",
		"weapon_railgun" => "sound/weapons/railgun/rg_hum.wav",
		"weapon_gauntlet" => "sound/weapons/melee/fsthum.wav",
		"weapon_bfg" => "sound/weapons/bfg/bfg_hum.wav",
		_ => null
	};

	protected override void OnUpdate()
	{
		base.OnUpdate();

		bool inHand = IsActive && !IsProxy && Holder is not null && Scene.Camera.IsValid();
		if ( !inHand )
		{
			if ( _view.IsValid() ) Hide();
			return;
		}

		if ( !_view.IsValid() ) Show();

		var camera = Scene.Camera.WorldTransform;
		float t = Time.Now;
		float speed = Holder.GameObject.GetComponentInParent<PlayerController>()?.Velocity.WithZ( 0 ).Length ?? 0;
		float walk = MathF.Min( 1, speed / 250 );

		// the gun drops back with each shot and eases forward again; it sways more when walking
		_kick = MathF.Max( 0, _kick - Time.Delta * 7 );
		float raise = MathF.Min( 1, _raised / 0.3f );
		var hand = _parts?.HandAt ?? new Vector3( 14, -6, -10 );
		var offset = hand + new Vector3(
			-_kick * 3.5f,
			MathF.Sin( t * 6 ) * 0.5f * walk,
			MathF.Sin( t * 1.4f ) * 0.15f + MathF.Abs( MathF.Sin( t * 6 ) ) * 0.6f * walk - (1 - raise) * 14 );
		// the game draws its gun for a 90 degree view; a narrower one would magnify it, so it is made smaller and nearer to look the same
		float fit = MathF.Tan( Scene.Camera.FieldOfView * MathF.PI / 360 );
		_view.WorldScale = fit;
		_view.WorldPosition = camera.PointToWorld( offset * fit );
		_view.WorldRotation = camera.Rotation * Rotation.FromPitch( _kick * -2.5f + (1 - raise) * 25 ) * (_parts?.HandRot ?? Rotation.Identity);

		// the flash is a model that shows for a moment; the barrel turns while the gun fires
		bool firing = _fired < 0.05f;
		if ( _flash.IsValid() ) _flash.Enabled = firing && _parts?.Flash is not null;
		if ( _barrel.IsValid() && _parts?.Barrel is not null )
		{
			_spin = (_spin + Time.Delta * (_fired < 0.25f ? 1400 : 0)) % 360;
			_barrel.LocalRotation = Rotation.FromRoll( _spin );
		}

		var hum = HumSound;
		if ( hum is not null && (_hum is null || !_hum.IsPlaying) ) _hum = Effects.Play( Game, hum, camera.Position );
		if ( _hum is { IsPlaying: true } ) _hum.Position = camera.Position;

		if ( Weapon is { AmmoInventory: not null } )
			DebugOverlay.ScreenText( new Vector2( global::Sandbox.Screen.Width - 120, global::Sandbox.Screen.Height - 60 ), Rounds.ToString(), 32 );
	}

	void Show()
	{
		_view = new GameObject( true, "q3 view weapon" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		if ( GetComponent<ModelRenderer>( true )?.Model is { } model ) _view.AddComponent<ModelRenderer>().Model = model;

		_parts = PartsOf( Game, ClassName );
		if ( _parts?.Flash is not null )
		{
			_flash = Attach( _view, _parts.Flash, "flash" );
			_flash.LocalPosition = _parts.FlashAt;
			_flash.Enabled = false;
		}
		if ( _parts?.Barrel is not null )
		{
			_barrel = Attach( _view, _parts.Barrel, "barrel" );
			_barrel.LocalPosition = _parts.BarrelAt;
		}

		// the gun comes up from below, with the switching sound
		_raised = 0;
		Effects.Play( Game, "sound/weapons/change.wav", Scene.Camera.WorldPosition );
	}

	void Hide()
	{
		_view.Destroy();
		_view = _flash = _barrel = null;
		_hum?.Stop();
		_hum = null;
	}

	/// <summary>A weapon that is put away is not updated again, so its view model goes with it.</summary>
	protected override void OnDisabled()
	{
		base.OnDisabled();
		if ( _view.IsValid() ) Hide();
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		if ( _view.IsValid() ) Hide();
	}
}

/// <summary>A spawnable weapon.</summary>
sealed class Q3WeaponPrefab( GameData game, Q3Weapon weapon, string model ) : ResourceLoader<IdTech3Mount>
{
	PrefabFile _prefab;

	public static void Register( MountContext context, GameData game )
	{
		foreach ( var weapon in Arsenal.All )
		{
			var short_ = weapon.Class["weapon_".Length..];
			var folder = short_ switch { "grenadelauncher" => "grenadel", "rocketlauncher" => "rocketl", "plasmagun" => "plasma", _ => short_ };
			var model = $"models/weapons2/{folder}/{folder}.md3";
			if ( !game.Fs.Exists( model ) ) continue;

			var prefab = new Q3WeaponPrefab( game, weapon, model );
			prefab.Tags.Add( "weapon" );
			context.Add( ResourceType.PrefabFile, $"entities/items/{game.Dir}_{weapon.Class}.prefab", prefab );
		}
	}

	protected override object Load()
	{
		var path = game.FileResourcePath( model, ".vmdl" );
		var builder = new PrefabBuilder().WithName( Path ).WithMetadata( "Title", weapon.Name )
			.WithMetadata( "Group", Host.Title ).WithMetadata( "PreviewModel", path );
		using ( builder.Scope() )
		{
			Sandbox.Game.ActiveScene.Enabled = false;
			var root = new GameObject( true, weapon.Name ) { NetworkMode = NetworkMode.Object };
			root.Tags.Add( "removable" );
			var renderer = root.AddComponent<ModelRenderer>();
			renderer.Model = Model.Load( path );
			var item = root.AddComponent<Q3PlayerWeapon>();
			item.ClassName = weapon.Class;
			item.Game = game.Key;
			item.Rounds = weapon.Loaded;
			item.DisplayName = weapon.Name;
			item.PrimaryDelay = weapon.Interval;
			item.PrimaryAutomatic = true;
			// ammunition is counted in Rounds, not in the sandbox's own pools
			item.UsesAmmo = false;
			item.UsesClips = false;
			var box = root.AddComponent<BoxCollider>();
			box.Scale = renderer.Model.Bounds.Size;
			box.Center = renderer.Model.Bounds.Center;
			root.AddComponent<Rigidbody>();
		}
		return _prefab = builder.Create();
	}

	protected override void Shutdown() => PrefabBuilder.Destroy( _prefab );
}
