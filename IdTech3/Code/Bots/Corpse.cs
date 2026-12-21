using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>
/// What a dead character leaves behind, as in the game's body queue: the body lies for five seconds, then sinks into the
/// floor at ten units a second and is gone at six and a half.
/// </summary>
public sealed class Corpse : Component, Component.IDamageable, IQ3Remains
{
	TimeSince _age;

	/// <summary>What is left of the dead character's health; below the gib line it bursts.</summary>
	public float Health { get; set; }

	/// <summary>The game whose gib models to throw.</summary>
	public string Game { get; set; }

	void IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( IsProxy || !GameObject.IsValid() ) return;
		Health -= damage.Damage;
		if ( Health > Bot.GibHealth ) return;
		if ( Q3Settings.Gibs ) Effects.Gibs( Game, WorldPosition );
		GameObject.Destroy();
	}

	protected override void OnStart() => _age = 0;

	protected override void OnUpdate()
	{
		if ( _age > 5 ) WorldPosition -= Vector3.Up * U( 10 ) * Time.Delta;
	}

	/// <summary>A copy of a body in its death animation, where it fell; <paramref name="at"/> is the feet.</summary>
	internal static GameObject Leave( BotAnimator animator, ModelRenderer from, Vector3 at, Rotation facing, float health )
	{
		var corpse = Effects.Make( "q3 corpse", at, 6.5f );
		corpse.WorldRotation = facing;
		var visual = new GameObject( corpse, true, "Model" ) { LocalPosition = Vector3.Up * Bot.OriginHeight };
		var renderer = visual.AddComponent<ModelRenderer>();
		renderer.Model = from.Model;
		renderer.MaterialGroup = from.MaterialGroup;
		var own = corpse.AddComponent<BotAnimator>();
		own.Game = animator.Game;
		own.Folder = animator.Folder;
		own.Die();
		// the game's dead body box: as wide as a player, sixteen units high at the feet, so shots hit it and feet step over it
		corpse.Tags.Add( "npc" );
		var hull = new GameObject( corpse, true, "Collider" );
		var box = hull.AddComponent<BoxCollider>();
		box.Scale = U( new Vector3( 30, 30, 16 ) );
		box.Center = Vector3.Up * U( 8 ); // the root is at the feet
		var body = corpse.AddComponent<Corpse>();
		body.Health = health;
		body.Game = animator.Game;
		return corpse;
	}
}
