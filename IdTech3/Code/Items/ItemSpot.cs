using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>An item on the map: can be taken, and comes back after its respawn time.</summary>
[Title( "idTech3 Item Spot" ), Category( "idTech3" ), Icon( "inventory_2" )]
public sealed class ItemSpot : Component, IQ3Item
{
	[Property] public string ClassName { get; set; }

	[Property] public string Game { get; set; }

	/// <summary>Left by someone who died: taken once, and gone after a while.</summary>
	[Property] public bool Dropped { get; set; }

	/// <summary>Hangs in the air where the map put it (spawnflags 1).</summary>
	[Property] public bool Suspended { get; set; }

	/// <summary>The map's own respawn time for this item ("wait"), 0 for the game's default.</summary>
	[Property] public float Wait { get; set; }

	/// <summary>Has a targetname: not there at the start, only handed over by a target_give (FinishSpawningItem).</summary>
	[Property] public bool GiveOnly { get; set; }

	protected override void OnEnabled() => Registry<ItemSpot>.Add( this );
	protected override void OnDisabled() => Registry<ItemSpot>.Remove( this );

	TimeUntil _back;
	bool _settled;

	/// <summary>Quake III lets an item fall to the floor when the map starts: it rests 15 units up, the half height of its box.</summary>
	protected override void OnStart()
	{
		if ( GiveOnly )
		{
			_taken = true;
			_back = 1e9f;
			Show( false );
			return;
		}
		if ( Dropped || Suspended || _settled ) return;
		_settled = true;
		var from = WorldPosition;
		var hit = Scene.Trace.Box( BBox.FromPositionAndSize( Vector3.Zero, U( 30 ) ), from, from + Vector3.Down * U( 4096 ) )
			.WithoutTags( "npc", "player", "trigger" ).Run();
		if ( hit.Hit && !hit.StartedSolid && hit.EndPosition.z < from.z ) WorldPosition = hit.EndPosition;
	}
	TimeUntil _expires = 30;
	bool _taken;

	/// <summary>A weapon falls where its owner died. The gauntlet and machinegun everyone has are not left.</summary>
	public static void Drop( string game, string className, Vector3 from )
	{
		if ( className is "weapon_gauntlet" or "weapon_machinegun" || GameData.Find( game ) is not { } data ) return;
		var floor = Sandbox.Game.ActiveScene.Trace.Ray( from, from + Vector3.Down * U( 1024 ) ).WithoutTags( "npc", "player", "trigger" ).Run();
		if ( !floor.Hit ) return;

		var spot = new GameObject( true, $"dropped {className}" ) { Flags = GameObjectFlags.NotSaved };
		spot.WorldPosition = floor.HitPosition + Vector3.Up * U( 16 );
		var marker = spot.AddComponent<ItemSpot>();
		marker.ClassName = className;
		marker.Game = game;
		marker.Dropped = true;

		var folder = Arsenal.WeaponFolder( className );
		ItemBob.Attach( spot, data, className, $"models/weapons2/{folder}/{folder}.md3" );
	}

	public bool Available => !_taken;

	/// <summary>Seconds until it is back, 0 when it is there.</summary>
	public float SecondsLeft => _taken ? MathF.Max( 0, _back.Relative ) : 0;

	/// <summary>Quake III's respawn times in seconds.</summary>
	float RespawnTime => Q3Settings.ItemRespawnTime > 0 ? Q3Settings.ItemRespawnTime : Wait > 0 ? Wait : ClassName switch
	{
		_ when ClassName.StartsWith( "weapon_" ) => 5,
		_ when ClassName.StartsWith( "ammo_" ) => 40,
		_ when ClassName.StartsWith( "item_armor" ) => 25,
		_ when ClassName.StartsWith( "item_health" ) => 35,
		_ => 120
	};

	public void Take( GameObject by = null )
	{
		if ( _taken ) return;
		_taken = true;
		// Touch_Item: G_UseTargets( ent, other ): q3dm11's quad sets off its grenade traps
		if ( GetComponent<Id3Entity>() is { Target: { Length: > 0 } target } ) Id3Entity.FireTargets( Scene, target, by ?? GameObject );
		if ( Dropped ) GameObject.Destroy();
		// items that do not come back (the setting) stay gone
		_back = RespawnTime;
		Show( false );
	}

	public void Show( bool shown )
	{
		foreach ( var child in GameObject.Children )
			child.Enabled = shown;
	}

	protected override void OnFixedUpdate()
	{
		if ( Dropped && _expires )
		{
			GameObject.Destroy();
			return;
		}
		if ( _taken && _back && Q3Settings.ItemRespawn )
		{
			_taken = false;
			Show( true );
		}
		if ( !_taken ) GiveToPlayers();
	}

	/// <summary>Players take weapons, ammunition, health and armour.</summary>
	void GiveToPlayers()
	{
		if ( ClassName is null ) return;
		bool gear = ClassName.StartsWith( "weapon_" ) || ClassName.StartsWith( "ammo_" );
		bool power = PlayerPowerups.Supported( ClassName );
		if ( !gear && !power && !ClassName.StartsWith( "item_health" ) && !ClassName.StartsWith( "item_armor" ) ) return;

		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var offset = player.WorldPosition + Vector3.Up * U( 24 ) - WorldPosition;
			if ( player.IsProxy || offset.WithZ( 0 ).LengthSquared > U( 36 ) * U( 36 ) || MathF.Abs( offset.z ) > U( 56 ) ) continue;
			if ( !Apply( player ) ) continue;
			Taken( player.WorldPosition, player.GameObject );
			return;
		}
	}

	/// <summary>What the item does for a player; false if it is no use to them now.</summary>
	bool Apply( PlayerController player )
	{
		bool gear = ClassName.StartsWith( "weapon_" ) || ClassName.StartsWith( "ammo_" );
		if ( PlayerPowerups.Supported( ClassName ) )
		{
			player.GameObject.Components.GetOrCreate<PlayerPowerups>().Give( ClassName, Game );
			return true;
		}
		if ( !gear && !ClassName.StartsWith( "item_health" ) && !ClassName.StartsWith( "item_armor" ) ) return false;
		if ( !gear ) return Heal( player.GameObject );
		if ( player.GetComponent<BaseInventoryComponent>() is not { } inventory ) return false;

		if ( Arsenal.All.FirstOrDefault( w => w.AmmoClass == ClassName ) is { } boxed )
		{
			var held = inventory.Items.OfType<Q3PlayerWeapon>().FirstOrDefault( w => w.ClassName == boxed.Class );
			if ( held is null || held.Rounds >= 200 ) return false;
			held.Rounds = Math.Min( 200, held.Rounds + boxed.Box );
			return true;
		}
		if ( GameData.Find( Game ) is not { } game ) return false;
		var weapons = inventory.Items.OfType<Q3PlayerWeapon>().Where( w => w.ClassName == ClassName ).ToList();
		if ( weapons.Count > 0 && weapons[0].Rounds >= 200 ) return false;
		if ( weapons.Count > 0 ) weapons[0].Rounds = Math.Min( 200, weapons[0].Rounds + (weapons[0].Weapon?.Loaded ?? 10) );
		else if ( inventory.Pickup( $"mount://{game.Ident}/entities/items/{game.Dir}_{ClassName}.prefab" ) is null ) return false;
		return true;
	}

	/// <summary>
	/// target_give: the item goes straight to whoever set it off (Touch_Item), with its pickup sound, wherever they are.
	/// A give-only item stays hidden afterwards.
	/// </summary>
	public bool GiveTo( GameObject who )
	{
		if ( ClassName is null || !who.IsValid() ) return false;
		bool given = who.Components.GetInAncestorsOrSelf<IQ3Actor>() is { Alive: true } bot
			? bot.Pickup( ClassName )
			: who.Components.GetInAncestorsOrSelf<PlayerController>() is { IsProxy: false } player && Apply( player );
		if ( given ) Effects.Play( Game, PickupSound( ClassName ), who.WorldPosition );
		return given;
	}

	/// <summary>The sound the game plays for picking this item up.</summary>
	public static string PickupSound( string item ) => item switch
	{
		_ when item.StartsWith( "weapon_" ) => "sound/misc/w_pkup.wav",
		_ when item.StartsWith( "ammo_" ) => "sound/misc/am_pkup.wav",
		"item_armor_shard" => "sound/misc/ar1_pkup.wav",
		"item_armor_combat" => "sound/misc/ar2_pkup.wav",
		"item_armor_body" => "sound/misc/ar3_pkup.wav",
		"item_health_small" => "sound/items/s_health.wav",
		"item_health" => "sound/items/n_health.wav",
		"item_health_large" => "sound/items/l_health.wav",
		"item_health_mega" => "sound/items/m_health.wav",
		"item_quad" => "sound/items/quaddamage.wav",
		"item_haste" => "sound/items/haste.wav",
		"item_regen" => "sound/items/regeneration.wav",
		"item_invis" => "sound/items/invisibility.wav",
		"item_enviro" => "sound/items/protect.wav",
		"item_flight" => "sound/items/flight.wav",
		_ when item.StartsWith( "holdable_" ) => "sound/items/holdable.wav",
		_ => null
	};

	/// <summary>Taken by a player: the pickup sound, and gone until it respawns.</summary>
	void Taken( Vector3 at, GameObject by = null )
	{
		Effects.Play( Game, PickupSound( ClassName ), at );
		Take( by );
	}

	/// <summary>
	/// The host game's player keeps its own Health and Armour, found by name. Small and mega health
	/// and shards go to double the usual limit, as in Quake III.
	/// </summary>
	bool Heal( GameObject player )
	{
		var armour = ClassName.StartsWith( "item_armor" );
		var (amount, over) = ClassName switch
		{
			"item_health_small" => (5f, true),
			"item_health" => (25f, false),
			"item_health_large" => (50f, false),
			"item_health_mega" => (100f, true),
			"item_armor_shard" => (5f, true),
			"item_armor_body" => (100f, true),
			_ => (50f, true)
		};

		foreach ( var component in player.Components.GetAll( FindMode.EverythingInSelfAndAncestors ) )
		{
			var type = TypeLibrary.GetType( component.GetType() );
			var value = type?.GetProperty( armour ? "Armour" : "Health" );
			var max = type?.GetProperty( armour ? "MaxArmour" : "MaxHealth" );
			if ( value?.PropertyType != typeof( float ) || max?.PropertyType != typeof( float ) ) continue;

			var now = (float)value.GetValue( component );
			var limit = (float)max.GetValue( component ) * (over ? 2 : 1);
			if ( now >= limit ) return false;
			value.SetValue( component, MathF.Min( limit, now + amount ) );
			return true;
		}
		return false;
	}
}
