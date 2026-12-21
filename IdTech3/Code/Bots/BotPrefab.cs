using static IdTech3.Q3Scale;
using IdTech3.Formats;

namespace IdTech3;

/// <summary>A spawnable bot for one entry of scripts/bots.txt.</summary>
sealed class BotPrefab( GameData game, string name, string model, string script ) : ResourceLoader<IdTech3Mount>
{
	PrefabFile _prefab;

	/// <summary>The spawn menu's picture of this bot, when the game has an icon for it.</summary>
	string Icon { get; set; }

	/// <summary>Register every bot of the game's roster that has a player model.</summary>
	public static void Register( MountContext context, GameData game, IReadOnlyList<string> files )
	{
		if ( !files.Contains( "scripts/bots.txt" ) ) return;

		var tokens = new Tokenizer( game.Fs.ReadText( "scripts/bots.txt" ) );
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		while ( !tokens.AtEnd )
		{
			if ( tokens.Next() != "{" ) continue;
			var fields = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
			for ( var key = tokens.Next(); key != "}" && key.Length > 0; key = tokens.Next() )
				fields[key] = tokens.Next( false );

			if ( !fields.TryGetValue( "name", out var name ) || !fields.TryGetValue( "model", out var model ) || !fields.TryGetValue( "aifile", out var ai ) )
				continue;
			var lower = $"models/players/{model.Split( '/' )[0].ToLowerInvariant()}/lower.md3";
			// the assembled player model is only registered when all three parts exist; a bot without it would spawn as an error model
			var parts = $"models/players/{model.Split( '/' )[0].ToLowerInvariant()}";
			if ( !seen.Add( name ) || !game.Fs.Exists( lower ) || !game.Fs.Exists( $"{parts}/upper.md3" ) || !game.Fs.Exists( $"{parts}/head.md3" ) )
				continue;
			// a mod directory sees the base game's bots too: list only the ones it brings itself, or each would be spawnable twice
			if ( !game.IsBase && game.OwnerDir( lower ) != game.Dir )
				continue;

			var prefab = new BotPrefab( game, name, model.ToLowerInvariant(), PathUtil.Normalize( $"botfiles/{ai}" ) );
			// the character's own icon, drawn flat, in place of a render of the model
			var folderName = model.Split( '/' )[0].ToLowerInvariant();
			var skinName = model.Contains( '/' ) ? model.Split( '/' )[1].ToLowerInvariant() : "default";
			var icon = game.FindImage( $"models/players/{folderName}/icon_{skinName}" ) ?? game.FindImage( $"models/players/{folderName}/icon_default" );
			if ( icon is not null )
			{
				var key = $"{game.Dir}/icons/bots/{name.ToLowerInvariant()}";
				context.Add( ResourceType.Model, key, new IconModelLoader( game, PathUtil.StripExtension( icon ) ) );
				prefab.Icon = $"mount://{game.Ident}/{key}.vmdl";
			}
			prefab.Tags.Add( "npc" );
			context.Add( ResourceType.PrefabFile, $"entities/npcs/{game.Dir}_{name.ToLowerInvariant()}.prefab", prefab );
		}
	}

	protected override object Load()
	{
		var parts = model.Split( '/' );
		var folder = $"models/players/{parts[0]}";
		var path = game.ResourcePath( $"{folder}/player", ".vmdl" );
		if ( game.OwnerDir( $"{folder}/lower.md3" ) is var owner && owner != game.Dir )
			path = $"mount://{game.Ident}/{owner}/{folder}/player.vmdl";

		var builder = new PrefabBuilder().WithName( Path ).WithMetadata( "Title", name )
			.WithMetadata( "Group", Host.Title ).WithMetadata( "PreviewModel", Icon ?? path );
		using ( builder.Scope() )
		{
			Game.ActiveScene.Enabled = false;
			var go = new GameObject( true, name ) { NetworkMode = NetworkMode.Object };
			go.Tags.Add( "npc" );

			// the model's origin is the player origin, above the feet
			var visual = new GameObject( go, true, "Model" ) { LocalPosition = Vector3.Up * Bot.OriginHeight };
			// the model is swapped per animation frame (BotAnimator); the skinned renderer draws nothing for it
			var renderer = visual.AddComponent<ModelRenderer>();
			renderer.Model = Model.Load( path );
			if ( parts.Length > 1 && parts[1] != "default" ) renderer.MaterialGroup = parts[1];

			var hull = new GameObject( go, true, "Collider" );
			// the game's player box: 30 by 30, 56 tall from the feet (a 15 radius capsule was up to a third
			// smaller a target than the bots of the game shoot at)
			var box = hull.AddComponent<BoxCollider>();
			box.Scale = U( new Vector3( 30, 30, 56 ) );
			box.Center = Vector3.Up * U( 28 );
			// the physics gun grabs rigid bodies: this one stays put until it takes hold (Bot follows it while held)
			var body = hull.AddComponent<Rigidbody>();
			body.MotionEnabled = false;
			body.Gravity = false;
			body.Locking = new PhysicsLock { Pitch = true, Roll = true };

			var animator = go.AddComponent<BotAnimator>();
			animator.Game = game.Key;
			animator.Folder = folder;

			var bot = go.AddComponent<Bot>();
			bot.Game = game.Key;
			bot.Script = script;
		}
		return _prefab = builder.Create();
	}

	protected override void Shutdown() => PrefabBuilder.Destroy( _prefab );
}
