namespace IdTech3;

/// <summary>
/// Dresses a player as a Quake III character: their own body is hidden and the character's model
/// follows them, running and standing as the bots do. In first person neither is drawn.
/// </summary>
[Title( "idTech3 Player Model" ), Category( "idTech3" ), Icon( "accessibility_new" )]
public sealed class Q3PlayerModel : Component
{
	[Property] public string Game { get; set; }
	[Property] public string Character { get; private set; }

	GameObject _body;

	/// <summary>Whether a Quake III body is on.</summary>
	public bool Dressed => _body.IsValid();

	ModelRenderer _renderer;
	readonly List<SkinnedModelRenderer> _hidden = [];

	/// <summary>Wear a character from the game's roster. False when there is no such character.</summary>
	public bool Wear( string game, string name )
	{
		if ( GameData.Find( game ) is not { } data ) return false;
		var prefab = GameObject.GetPrefab( $"mount://{data.Ident}/entities/npcs/{data.Dir}_{name.ToLowerInvariant()}.prefab" );
		if ( prefab is null ) return false;

		// borrow the model and animator of that character's bot, without the bot
		var copy = prefab.Clone( WorldPosition );
		var animator = copy.GetComponent<BotAnimator>();
		var source = copy.GetComponentInChildren<ModelRenderer>();
		if ( animator is null || source is null )
		{
			copy.Destroy();
			return false;
		}

		Remove();
		Game = game;
		Character = name;
		_body = new GameObject( GameObject, true, "q3 body" ) { Flags = GameObjectFlags.NotSaved };
		var visual = new GameObject( _body, true, "Model" ) { LocalPosition = Vector3.Up * Bot.OriginHeight };
		_renderer = visual.AddComponent<ModelRenderer>();
		_renderer.Model = source.Model;
		_renderer.MaterialGroup = source.MaterialGroup;
		var own = _body.AddComponent<BotAnimator>();
		own.Game = animator.Game;
		own.Folder = animator.Folder;
		copy.Destroy();
		return true;
	}

	/// <summary>Back to their own body.</summary>
	public void Remove()
	{
		_body?.Destroy();
		_body = null;
		foreach ( var renderer in _hidden.Where( r => r.IsValid() ) ) renderer.Enabled = true;
		_hidden.Clear();
	}

	protected override void OnUpdate()
	{
		if ( !_body.IsValid() || GetComponent<PlayerController>() is not { } player ) return;

		foreach ( var renderer in Components.GetAll<SkinnedModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( !renderer.Enabled || renderer.GameObject.Tags.Has( "viewmodel" ) ) continue;
			renderer.Enabled = false;
			_hidden.Add( renderer );
		}

		// the body faces where the player looks, and is not drawn from inside its own head
		_body.WorldRotation = Rotation.FromYaw( player.EyeAngles.yaw );
		if ( _renderer.IsValid() )
			_renderer.Enabled = player.IsProxy || player.ThirdPerson || (Scene.Camera.WorldPosition - player.EyePosition).Length > 24;

		var animator = _body.GetComponent<BotAnimator>();
		if ( GetComponent<BaseInventoryComponent>()?.ActiveItem is Q3PlayerWeapon weapon )
		{
			var folder = Bot.WeaponFolder( weapon.ClassName );
			animator.Held = folder is null ? null : $"models/weapons2/{folder}/{folder}.md3";
		}
		else animator.Held = null;
	}

	protected override void OnDestroy() => Remove();
}

public sealed partial class Q3Match
{
	/// <summary>q3_model sarge, or q3_model none.</summary>
	[ConCmd( "q3_model" )]
	public static void SetModel( string name )
	{
		if ( LocalPlayer is not { } player || Current?.GetAllComponents<BotMap>().FirstOrDefault() is not { } map ) return;
		var worn = player.GameObject.Components.GetOrCreate<Q3PlayerModel>();
		if ( name.Equals( "none", StringComparison.OrdinalIgnoreCase ) ) worn.Destroy();
		else if ( !worn.Wear( map.Game, name ) ) Log.Warning( $"q3_model: no character '{name}'" );
	}
}
