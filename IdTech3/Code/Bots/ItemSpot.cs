namespace IdTech3;

/// <summary>An item on the map: can be taken, and comes back after its respawn time.</summary>
[Title( "idTech3 Item Spot" ), Category( "idTech3" ), Icon( "inventory_2" )]
public sealed class ItemSpot : Component
{
	[Property] public string ClassName { get; set; }

	[Property] public string Game { get; set; }

	TimeUntil _back;
	bool _taken;

	public bool Available => !_taken;

	/// <summary>Quake III's respawn times in seconds.</summary>
	float RespawnTime => ClassName switch
	{
		_ when ClassName.StartsWith( "weapon_" ) => 5,
		_ when ClassName.StartsWith( "ammo_" ) => 40,
		_ when ClassName.StartsWith( "item_armor" ) => 25,
		_ when ClassName.StartsWith( "item_health" ) => 35,
		_ => 120
	};

	public void Take()
	{
		_taken = true;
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
		if ( _taken && _back )
		{
			_taken = false;
			Show( true );
		}
		if ( !_taken ) GiveToPlayers();
	}

	/// <summary>Players take weapons and ammunition; their health belongs to the game they are playing.</summary>
	void GiveToPlayers()
	{
		if ( ClassName is null || !(ClassName.StartsWith( "weapon_" ) || ClassName.StartsWith( "ammo_" )) ) return;

		foreach ( var player in Scene.GetAllComponents<PlayerController>() )
		{
			var offset = player.WorldPosition + Vector3.Up * 24 - WorldPosition;
			if ( player.IsProxy || offset.WithZ( 0 ).LengthSquared > 36 * 36 || MathF.Abs( offset.z ) > 56 ) continue;
			if ( player.GetComponent<BaseInventoryComponent>() is not { } inventory ) continue;

			if ( Arsenal.All.FirstOrDefault( w => w.AmmoClass == ClassName ) is { } boxed )
			{
				var held = inventory.Items.OfType<Q3PlayerWeapon>().FirstOrDefault( w => w.ClassName == boxed.Class );
				if ( held is null || held.Rounds >= 200 ) continue;
				held.Rounds = Math.Min( 200, held.Rounds + boxed.Box );
			}
			else
			{
				if ( GameData.Find( Game ) is not { } game ) continue;
				var weapons = inventory.Items.OfType<Q3PlayerWeapon>().Where( w => w.ClassName == ClassName ).ToList();
				if ( weapons.Count > 0 && weapons[0].Rounds >= 200 ) continue;
				if ( weapons.Count > 0 ) weapons[0].Rounds = Math.Min( 200, weapons[0].Rounds + (weapons[0].Weapon?.Loaded ?? 10) );
				else if ( inventory.Pickup( $"mount://{game.Ident}/entities/items/{game.Dir}_{ClassName}.prefab" ) is null ) continue;
			}
			Take();
			return;
		}
	}
}
