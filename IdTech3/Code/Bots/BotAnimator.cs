using IdTech3.Formats;

namespace IdTech3;

/// <summary>
/// Plays a player model's own vertex animation by swapping in one model per frame,
/// built from the MD3 files when first needed and shared between bots.
/// </summary>
[Title( "idTech3 Bot Animator" ), Category( "idTech3" ), Icon( "animation" )]
public sealed class BotAnimator : Component
{
	[Property] public string Game { get; set; }
	/// <summary>For example "models/players/sarge".</summary>
	[Property] public string Folder { get; set; }

	static readonly Dictionary<(string, int, int), Model> Frames = new();

	PlayerAnimations _anims;
	ModelRenderer _renderer;
	Vector3 _last;
	float _time;
	TimeUntil _attackDone;

	public void Attack() => _attackDone = 0.2f;

	protected override void OnStart()
	{
		_renderer = GetComponentInChildren<ModelRenderer>();
		_last = WorldPosition;
	}

	protected override void OnUpdate()
	{
		var game = GameData.Find( Game );
		if ( game is null || !_renderer.IsValid() || Time.Delta <= 0 ) return;
		_anims ??= PlayerAnimations.Parse( game.Fs.ReadText( $"{Folder}/animation.cfg" ) );
		if ( _anims.Anims.Count <= PlayerAnimations.LegsIdle ) return;

		bool moving = (WorldPosition - _last).WithZ( 0 ).Length / Time.Delta > 40;
		_last = WorldPosition;
		_time += Time.Delta;

		int legs = Frame( moving ? PlayerAnimations.LegsRun : PlayerAnimations.LegsIdle );
		int torso = Frame( _attackDone ? PlayerAnimations.TorsoStand : PlayerAnimations.TorsoAttack );

		var key = ($"{Game}/{Folder}", legs, torso);
		if ( !Frames.TryGetValue( key, out var model ) || !model.IsValid() )
			Frames[key] = model = PlayerModelLoader.Build( game, Folder, ".md3", legs, torso, $"{Game}/{Folder}/f{legs}_{torso}.vmdl" );
		if ( model is not null && _renderer.Model != model ) _renderer.Model = model;
	}

	int Frame( int index )
	{
		var a = _anims.Anims[index];
		return a.Count <= 1 ? a.First : a.First + (int)(_time * Math.Max( 1, a.Fps )) % a.Count;
	}
}
