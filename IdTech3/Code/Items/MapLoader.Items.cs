using IdTech3.Formats;
namespace IdTech3;

/// <summary>Items, weapons and shooters on a loaded map: what the map loader places, this part makes work.</summary>
sealed partial class MapLoader
{
	partial void SpawnItem( GameObject spot, Entity e )
	{
		var marker = spot.AddComponent<ItemSpot>();
		marker.ClassName = (e.ClassName ?? "").ToLowerInvariant();
		marker.Game = _game.Key;
		// spawnflags 1 is SUSPENDED: it hangs where the map puts it instead of falling to the floor (q3dm17's shards)
		marker.Suspended = int.TryParse( e.Get( "spawnflags" ), out var flags ) && (flags & 1) != 0;
		if ( float.TryParse( e.Get( "wait" ), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wait ) && wait > 0 )
			marker.Wait = wait;
	}

	partial void SpawnShooter( GameObject go, Entity e )
	{
		var shooter = go.AddComponent<Q3Shooter>();
		shooter.Game = _game.Key;
		shooter.Weapon = (e.ClassName ?? "").ToLowerInvariant() switch { "shooter_grenade" => "weapon_grenadelauncher", "shooter_plasma" => "weapon_plasmagun", _ => "weapon_rocketlauncher" };
		shooter.Direction = e.MoveDir;
		if ( FindTargetEntity( e.Target ) is { } aim ) shooter.AimAt = Pos( aim );
		shooter.Spread = MathF.Sin( e.Float( "random", 1 ) * MathF.PI / 180 );
	}

	/// <summary>Players who are not wearing a Quake III body burst into gibs too.</summary>
	partial void ItemsLoaded( GameObject world ) => world.AddComponent<Q3PlayerGibs>().Game = _game.Key;
}

public abstract partial class IdTech3Mount
{
	static partial void RegisterItems( MountContext context, GameData game ) => Q3WeaponPrefab.Register( context, game );
}
