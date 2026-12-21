namespace IdTech3;

/// <summary>An actor that fights: it hears gunfire and is told when its rail hits. Bots implement this.</summary>
public interface IQ3Fighter : IQ3Actor
{
	void Hear( GameObject shooter );
	void RailHit();
}

/// <summary>A body lying on the map that splash damage can still burst.</summary>
public interface IQ3Remains : Component.IDamageable
{
	Vector3 WorldPosition { get; }
}

/// <summary>A player wearing a Quake III body, which carries its own gun in its hand.</summary>
public interface IQ3Wearer
{
	bool Dressed { get; }
}
