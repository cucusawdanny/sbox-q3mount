using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>
/// A Quake III weapon in a player's hands, with the game's own numbers, sounds and models. The view model
/// and the model in the player's hand are the framework's: it hides the first from walls and puts the second
/// on the hand of whatever body the player has (the citizen's, or a Quake III character's).
/// </summary>
[Title( "idTech3 Weapon" ), Category( "idTech3" ), Icon( "rocket" )]
public sealed class Q3PlayerWeapon : BaseCombatWeapon
{
	[Property] public string ClassName { get; set; }
	[Property] public string Game { get; set; }

	/// <summary>Ammo held for this weapon.</summary>
	[Property, Sync] public int Rounds { get; set; }

	/// <summary>The model lying on the floor; it is hidden while someone holds the weapon.</summary>
	[Property] public ModelRenderer Pickup { get; set; }

	TimeSince _fired = 10, _raised, _dry = 10, _swing = 10;
	TimeUntil _ready;
	float _kick, _spin;
	SoundHandle _hum;
	GameObject _seenView;

	public Q3Weapon Weapon => Arsenal.All.FirstOrDefault( w => w.Class == ClassName );

	public override bool CanPrimaryAttack()
	{
		if ( Weapon is not { } w ) return false;
		if ( w.AmmoInventory is null || Rounds > 0 ) return _ready; // fire-rate cooldown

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
		if ( Weapon is not { } weapon ) return;
		if ( weapon.Class == "weapon_gauntlet" )
		{
			_swing = 0;
			if ( !CanPrimaryAttack() || !GauntletReaches() ) return;
		}
		else if ( !CanPrimaryAttack() ) return;

		SetNextPrimaryFire( weapon.Interval );
		_ready = weapon.Interval * PlayerPowerups.FireScale( Holder?.GameObject );
		if ( weapon.AmmoInventory is not null ) Rounds--;
		var aim = AimRay;
		var shooter = Holder?.GameObject ?? GameObject.Root;
		_fired = 0;
		_kick = weapon.Class is "weapon_gauntlet" or "weapon_lightning" ? 0.25f : 1;
		// shots leave from the body's eye as in the game, even when the camera is behind it in third person: aimed at
		// what the camera's crosshair is on
		var start = aim.Position;
		var forward = aim.Forward;
		if ( shooter.GetComponent<PlayerController>() is { } body && (body.EyePosition - aim.Position).Length > U( 8 ) )
		{
			var target = Scene.Trace.Ray( aim.Position, aim.Position + aim.Forward * U( 8192 ) ).IgnoreGameObjectHierarchy( shooter ).Run().EndPosition;
			start = body.EyePosition;
			forward = (target - start).Normal;
		}
		Arsenal.Fire( Scene, weapon, shooter, start, forward, PlayerPowerups.DamageScale( shooter ), Game );
		if ( weapon.AmmoInventory is not null && Rounds <= 0 ) SwitchAway();
	}

	/// <summary>The gauntlet strikes only something that takes damage within reach (CheckGauntletAttack).</summary>
	bool GauntletReaches()
	{
		var aim = AimRay;
		var shooter = Holder?.GameObject ?? GameObject.Root;
		var hit = Scene.Trace.Ray( aim.Position, aim.Position + aim.Forward * U( 32 + 14 ) ).IgnoreGameObjectHierarchy( shooter )
			.WithoutTags( "trigger", "missile", "playerclip" ).Run();
		return hit.Hit && hit.GameObject?.Components.GetInAncestorsOrSelf<IDamageable>() is not null;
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

	protected override void OnEnabled()
	{
		base.OnEnabled();
		if ( Pickup.IsValid() ) Pickup.Enabled = !IsHeld;
	}

	protected override void OnParentChanged( GameObject oldParent, GameObject newParent )
	{
		base.OnParentChanged( oldParent, newParent );
		if ( Pickup.IsValid() ) Pickup.Enabled = !IsHeld;
	}

	/// <summary>The gauntlet's blade whirs while fire is held (its firing sound, fstrun).</summary>
	string HumSound => ClassName == "weapon_gauntlet" && _swing < 0.15f ? "sound/weapons/melee/fstrun.wav" : null;

	/// <summary>The game draws its gun for a 90 degree view and puts it where the hands model says, measured from the eye.</summary>
	protected override void PlaceViewModel( CameraComponent camera, in CameraView view )
	{
		if ( !ViewModel.IsValid() || Owner is not { ThirdPerson: false } player )
		{
			base.PlaceViewModel( camera, view );
			return;
		}

		if ( ViewModel != _seenView )
		{
			// the gun comes up from below, with the switching sound
			_seenView = ViewModel;
			_raised = 0;
			Effects.Play( Game, "sound/weapons/change.wav", view.Position );
		}

		float t = Time.Now;
		float walk = MathF.Min( 1, player.Velocity.WithZ( 0 ).Length / U( 250 ) );
		_kick = MathF.Max( 0, _kick - Time.Delta * 7 );
		float raise = MathF.Min( 1, _raised / 0.3f );

		var hand = Parts( out var parts ) ? parts.HandAt : U( new Vector3( 14, -6, -10 ) );
		var offset = hand + U( new Vector3(
			-_kick * 3.5f,
			MathF.Sin( t * 6 ) * 0.5f * walk,
			MathF.Sin( t * 1.4f ) * 0.15f + MathF.Abs( MathF.Sin( t * 6 ) ) * 0.6f * walk - (1 - raise) * 14 ) );

		// a narrower view would magnify the gun, so it is made smaller and nearer to look the same
		float tangent = MathF.Tan( view.FieldOfView * MathF.PI / 360 );
		var rect = camera.ScreenRect;
		if ( camera.FovAxis != CameraComponent.Axis.Horizontal && rect.Height > 0 ) tangent *= rect.Width / rect.Height;

		var rotation = view.Rotation * Rotation.FromPitch( _kick * -2.5f + (1 - raise) * 25 ) * (Parts( out parts ) ? parts.HandRot : Rotation.Identity);
		ViewModel.WorldTransform = new Transform( view.Position + view.Rotation * (offset * tangent), rotation, tangent );
	}

	bool Parts( out WeaponParts parts ) => (parts = WeaponParts.Of( Game, ClassName )) is not null;

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !IsActive || IsProxy || Holder is null ) 
		{
			if ( _hum is not null ) { _hum.Stop(); _hum = null; }
			return;
		}

		// the first-person gun is not drawn in third person, and a Quake III body carries its own gun in its hand
		if ( ViewModel.IsValid() ) ViewModel.Enabled = Owner is { ThirdPerson: false };
		if ( WorldModel.IsValid() ) WorldModel.Enabled = Holder?.GameObject.GetComponent<IQ3Wearer>() is not { Dressed: true };

		// the flash is a model that shows for a moment; the barrel turns while the gun fires
		bool flashing = _fired < 0.05f;
		_spin = (_spin + Time.Delta * (_fired < 0.25f || _swing < 0.15f ? 1400 : 0)) % 360;
		foreach ( var model in new[] { ViewModel, WorldModel } )
		{
			if ( !model.IsValid() ) continue;
			foreach ( var part in model.Children )
			{
				if ( part.Name == "flash" ) part.Enabled = flashing;
				else if ( part.Name == "barrel" ) part.LocalRotation = (Parts( out var p ) ? p.BarrelRot : Rotation.Identity) * Rotation.FromRoll( _spin );
			}
		}

		var hum = HumSound;
		var ear = Scene.Camera.IsValid() ? Scene.Camera.WorldPosition : WorldPosition;
		if ( hum is null && _hum is not null ) { _hum.Stop(); _hum = null; }
		if ( hum is not null && (_hum is null || !_hum.IsPlaying) ) _hum = Effects.Play( Game, hum, ear );
		if ( _hum is { IsPlaying: true } ) _hum.Position = ear;

		if ( Weapon is { AmmoInventory: not null } )
			DebugOverlay.ScreenText( new Vector2( global::Sandbox.Screen.Width - 120, global::Sandbox.Screen.Height - 60 ), Rounds.ToString(), 32 );
	}

	protected override void OnDisabled()
	{
		base.OnDisabled();
		_hum?.Stop();
		_hum = null;
	}
}

/// <summary>Where the muzzle flash, spinning barrel and hand sit on a weapon model, read once from its tags.</summary>
sealed record WeaponParts( Model Flash, Model Barrel, Vector3 FlashAt, Vector3 BarrelAt, Vector3 HandAt, Rotation HandRot, Rotation BarrelRot )
{
	static readonly Dictionary<(string, string), WeaponParts> Known = new();

	public static WeaponParts Of( string game, string className )
	{
		if ( Known.TryGetValue( (game, className), out var known ) ) return known;
		Known[(game, className)] = null;
		if ( GameData.Find( game ) is not { } data ) return null;

		var folder = Arsenal.WeaponFolder( className );
		var body = $"models/weapons2/{folder}/{folder}.md3";
		if ( folder is null || !data.Fs.Exists( body ) ) return null;

		Model Load( string suffix ) => data.Fs.Exists( $"models/weapons2/{folder}/{folder}{suffix}.md3" )
			? Model.Load( data.ResourcePath( $"models/weapons2/{folder}/{folder}{suffix}.md3", ".vmdl" ) ) : null;
		var tags = Formats.Md3.Load( data.Read( body ), body ).Scaled( data.WorldScale );

		// the game holds the gun where its hands model says, measured from the eye
		var handFile = $"models/weapons2/{folder}/{folder}_hand.md3";
		var hand = data.Fs.Exists( handFile ) ? Formats.Md3.Load( data.Read( handFile ), handFile ).Scaled( data.WorldScale ).FindTag( "tag_weapon" ) : null;
		return Known[(game, className)] = new WeaponParts( Load( "_flash" ), Load( "_barrel" ),
			tags.FindTag( "tag_flash" )?.Origin ?? new Vector3( 30, 0, 0 ) * data.WorldScale, tags.FindTag( "tag_barrel" )?.Origin ?? default,
			hand?.Origin ?? new Vector3( 14, -6, -10 ) * data.WorldScale, hand is { } h ? Rotation.LookAt( h.Axis.Forward, h.Axis.Up ) : Rotation.Identity,
			tags.FindTag( "tag_barrel" ) is { } b ? Rotation.LookAt( b.Axis.Forward, b.Axis.Up ) : Rotation.Identity );
	}

	/// <summary>The flash and the barrel as children of a weapon model, for the weapon to switch and turn.</summary>
	public void Dress( GameObject model, bool overlay )
	{
		void Add( string name, Model what, Vector3 at, bool shown )
		{
			if ( what is null || what.IsError ) return;
			var part = new GameObject( model, shown, name ) { LocalPosition = at, LocalRotation = name == "barrel" ? BarrelRot : Rotation.Identity };
			var renderer = part.AddComponent<ModelRenderer>();
			renderer.Model = what;
			if ( overlay )
			{
				renderer.RenderOptions.Game = false;
				renderer.RenderOptions.Overlay = true;
			}
			part.Enabled = shown;
		}
		Add( "flash", Flash, FlashAt, false );
		Add( "barrel", Barrel, BarrelAt, true );
	}
}

/// <summary>A spawnable weapon.</summary>
sealed class Q3WeaponPrefab( GameData game, Q3Weapon weapon, string model ) : ResourceLoader<IdTech3Mount>
{
	PrefabFile _prefab;

	protected override ResourceLoader ResolveChild( string name, out ResourceType type )
	{
		type = ResourceType.PrefabFile;
		return name is "view.prefab" or "held.prefab" ? new Presentation( game, weapon, name == "view.prefab" ) : null;
	}

	/// <summary>How a hand holds each weapon.</summary>
	static string Hold( Q3Weapon weapon ) => weapon.Class switch
	{
		"weapon_gauntlet" => WeaponHolds.Pistol,
		"weapon_shotgun" => WeaponHolds.Shotgun,
		"weapon_grenadelauncher" or "weapon_rocketlauncher" or "weapon_bfg" => WeaponHolds.Shoulder,
		_ => WeaponHolds.Rifle
	};

	/// <summary>The weapon on the hand of a body, or in front of the eyes.</summary>
	sealed class Presentation( GameData game, Q3Weapon weapon, bool view ) : ResourceLoader<IdTech3Mount>
	{
		protected override object Load()
		{
			var folder = Arsenal.WeaponFolder( weapon.Class );
			if ( WeaponParts.Of( game.Key, weapon.Class ) is not { } parts
				|| Model.Load( game.ResourcePath( $"models/weapons2/{folder}/{folder}.md3", ".vmdl" ) ) is not { IsError: false } model ) return null;

			var builder = new PrefabBuilder().WithName( Path );
			using ( builder.Scope() )
			{
				Sandbox.Game.ActiveScene.Enabled = false;
				var go = new GameObject( true, view ? "View model" : "Held model" );
				var renderer = go.AddComponent<ModelRenderer>();
				renderer.Model = model;
				if ( view )
				{
					renderer.RenderOptions.Game = false;
					renderer.RenderOptions.Overlay = true;
				}
				parts.Dress( go, view );
				var presentation = go.AddComponent<BaseWeaponModel>();
				presentation.TracerEffect = null;
			}
			return builder.Create();
		}
	}

	public static void Register( MountContext context, GameData game )
	{
		foreach ( var weapon in Arsenal.All )
		{
			var short_ = weapon.Class["weapon_".Length..];
			var folder = short_ switch { "grenadelauncher" => "grenadel", "rocketlauncher" => "rocketl", "plasmagun" => "plasma", _ => short_ };
			var model = $"models/weapons2/{folder}/{folder}.md3";
			if ( !game.Fs.Exists( model ) ) continue;
			// as with bots: a mod directory lists only weapons whose model it provides itself
			if ( !game.IsBase && game.OwnerDir( model ) != game.Dir ) continue;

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
			item.Pickup = renderer;
			item.ViewModelPrefab = GameObject.GetPrefab( $"{Path}/view.prefab" );
			item.WorldModelPrefab = GameObject.GetPrefab( $"{Path}/held.prefab" );
			item.HoldType = Hold( weapon );
			item.Handedness = weapon.Class == "weapon_gauntlet" ? BaseCombatWeapon.WeaponHandedness.Right : BaseCombatWeapon.WeaponHandedness.Both;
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
