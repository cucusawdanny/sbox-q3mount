namespace IdTech3;

/// <summary>An item on the map: can be taken, and comes back after its respawn time.</summary>
[Title( "idTech3 Item Spot" ), Category( "idTech3" ), Icon( "inventory_2" )]
public sealed class ItemSpot : Component
{
	[Property] public string ClassName { get; set; }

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
		if ( !_taken || !_back ) return;
		_taken = false;
		Show( true );
	}
}
