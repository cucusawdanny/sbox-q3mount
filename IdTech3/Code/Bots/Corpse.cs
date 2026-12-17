namespace IdTech3;

/// <summary>
/// What a dead character leaves behind, as in the game's body queue: the body lies for five seconds, then sinks into the
/// floor at ten units a second and is gone at six and a half.
/// </summary>
public sealed class Corpse : Component
{
	TimeSince _age;

	protected override void OnStart() => _age = 0;

	protected override void OnUpdate()
	{
		if ( _age > 5 ) WorldPosition -= Vector3.Up * 10 * Time.Delta;
	}

	/// <summary>A copy of a body in its death animation, where it fell.</summary>
	internal static GameObject Leave( BotAnimator animator, ModelRenderer from, Vector3 at, Rotation facing )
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
		corpse.AddComponent<Corpse>();
		return corpse;
	}
}
