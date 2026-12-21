namespace IdTech3;

/// <summary>
/// Something that walks a map without a PlayerController (a bot). The map's triggers, movers and hazards reach it
/// through this, so the map loader works on its own and bots plug in when they are there.
/// Implementers register with <see cref="Registry{T}"/> while enabled.
/// </summary>
public interface IQ3Actor : Component.IDamageable, IValid
{
	GameObject GameObject { get; }
	Scene Scene { get; }
	Vector3 WorldPosition { get; }
	bool Alive { get; }
	/// <summary>The mover it is riding, if any: carried, not crushed.</summary>
	Component Platform { get; }
	void Teleport( Vector3 at, float yaw );
	void Launch( Vector3 velocity );
	/// <summary>One of its character's own sounds ("falling1").</summary>
	void Voice( string name );
	void RemovePowerups();
	/// <summary>target_give: the item handed straight to it; false when it could not take it.</summary>
	bool Pickup( string className );
}

/// <summary>A body drawn on the map that view volumes (fog, water) tint: bots, worn player models, items.</summary>
public interface IQ3Body
{
	GameObject GameObject { get; }
}

/// <summary>An item a target_give can hand out.</summary>
public interface IQ3Item
{
	bool GiveTo( GameObject who );
}

/// <summary>A player's held powerups, cleared by target_remove_powerups.</summary>
public interface IQ3Powerups
{
	void Clear();
}

/// <summary>The match being played, for entities that only exist in team games or only in free-for-all.</summary>
public interface IQ3Match
{
	bool Teams { get; }
}
