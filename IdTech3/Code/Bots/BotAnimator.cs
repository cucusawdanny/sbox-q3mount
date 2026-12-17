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

	static readonly Dictionary<(string, int, int, string), Model> Frames = new();

	PlayerAnimations _anims;
	string _path;
	ModelRenderer _renderer;
	Vector3 _last;
	float _time;
	TimeUntil _attackDone;

	public void Attack() => _attackDone = 0.2f;

	/// <summary>The weapon model in its hands.</summary>
	public string Held { get; set; }

	TimeSince _died;
	int _death = -1;

	/// <summary>Play one of the three death animations and stay down.</summary>
	public void Die()
	{
		_death = Sandbox.Game.Random.Int( 0, 2 ) * 2;
		_died = 0;
	}

	public void Revive() => _death = -1;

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
		float rise = (WorldPosition.z - _last.z) / Time.Delta;
		_last = WorldPosition;
		_time += Time.Delta;

		int legs, torso;
		if ( _death >= 0 )
		{
			var fall = _anims.Anims[_death];
			legs = torso = fall.First + Math.Min( fall.Count - 1, (int)(_died * Math.Max( 1, fall.Fps )) );
		}
		else
		{
			// in the air the legs play the jump once and hold it; on landing the landing plays once
			bool falling = rise < -250 && _anims.Anims.Count > LegsLand;
			if ( falling ) { _air += Time.Delta; _sinceLand = 99; }
			else if ( _air > 0 ) { _air = 0; _sinceLand = 0; }
			legs = falling ? Once( LegsJump, _air )
				: _sinceLand < 0.25f && _anims.Anims.Count > LegsLand ? Once( LegsLand, _sinceLand )
				: Frame( moving ? PlayerAnimations.LegsRun : PlayerAnimations.LegsIdle );
			torso = Frame( _attackDone ? PlayerAnimations.TorsoStand : PlayerAnimations.TorsoAttack );
		}

		var held = _death >= 0 ? null : Held;
		var key = (_path ??= $"{Game}/{Folder}", legs, torso, held);
		if ( !Frames.TryGetValue( key, out var model ) || !model.IsValid() )
			Frames[key] = model = PlayerModelLoader.Build( game, Folder, ".md3", legs, torso, $"{Game}/{Folder}/f{legs}_{torso}_{(held is null ? "" : PathUtil.StripExtension( PathUtil.FileName( held ) ))}.vmdl", held );
		if ( model is not null && _renderer.Model != model )
		{
			// the new frame has its own materials: keep the skin choice
			var skin = _renderer.MaterialGroup;
			_renderer.Model = model;
			_renderer.MaterialGroup = skin;
		}
	}

	const int LegsJump = 18, LegsLand = 19;
	float _air;
	TimeSince _sinceLand = 99;

	/// <summary>An animation that plays once and stays on its last frame.</summary>
	int Once( int index, float seconds )
	{
		var a = _anims.Anims[index];
		return a.First + Math.Min( Math.Max( 0, a.Count - 1 ), (int)(seconds * Math.Max( 1, a.Fps )) );
	}

	int Frame( int index )
	{
		var a = _anims.Anims[index];
		return a.Count <= 1 ? a.First : a.First + (int)(_time * Math.Max( 1, a.Fps )) % a.Count;
	}
}
