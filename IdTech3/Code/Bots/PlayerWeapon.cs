namespace IdTech3;

/// <summary>A Quake III weapon in a player's hands, with the game's own numbers, sounds and models.</summary>
[Title( "idTech3 Weapon" ), Category( "idTech3" ), Icon( "rocket" )]
public sealed class Q3PlayerWeapon : BaseCombatWeapon
{
	[Property] public string ClassName { get; set; }
	[Property] public string Game { get; set; }

	/// <summary>Ammo held for this weapon.</summary>
	[Property, Sync] public int Rounds { get; set; }

	GameObject _view;

	public Q3Weapon Weapon => Arsenal.All.FirstOrDefault( w => w.Class == ClassName );

	public override bool CanPrimaryAttack() => Weapon is { } w && (w.AmmoInventory is null || Rounds > 0);

	public override void PrimaryAttack()
	{
		if ( Weapon is not { } weapon || !CanPrimaryAttack() ) return;

		SetNextPrimaryFire( weapon.Interval );
		if ( weapon.AmmoInventory is not null ) Rounds--;
		var aim = AimRay;
		var shooter = Holder?.GameObject ?? GameObject.Root;
		Arsenal.Fire( Scene, weapon, shooter, aim.Position, aim.Forward, 1, Game );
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

	protected override void OnUpdate()
	{
		base.OnUpdate();

		bool inHand = IsActive && !IsProxy && Holder is not null && Scene.Camera.IsValid();
		if ( !inHand )
		{
			_view?.Destroy();
			_view = null;
			return;
		}

		if ( !_view.IsValid() )
		{
			_view = new GameObject( true, "q3 view weapon" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
			if ( GetComponent<ModelRenderer>( true )?.Model is { } model ) _view.AddComponent<ModelRenderer>().Model = model;
		}

		var camera = Scene.Camera.WorldTransform;
		_view.WorldPosition = camera.PointToWorld( new Vector3( 14, -6, -10 ) );
		_view.WorldRotation = camera.Rotation;
		if ( Weapon is { AmmoInventory: not null } )
			DebugOverlay.ScreenText( new Vector2( global::Sandbox.Screen.Width - 120, global::Sandbox.Screen.Height - 60 ), Rounds.ToString(), 32 );
	}

	protected override void OnDestroy()
	{
		base.OnDestroy();
		_view?.Destroy();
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
