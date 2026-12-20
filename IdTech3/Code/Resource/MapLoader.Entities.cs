using IdTech3.Formats;

namespace IdTech3;

sealed partial class MapLoader
{
	/// <summary>Player origins in Quake 3 style games are 24 units above the feet.</summary>
	float SpawnHeightOffset => IsQuakeStyle ? -24f * W : 0f;

	/// <summary>World units per map unit (the Quake III world scale; 1 for other games).</summary>
	float W => _bsp.WorldSpawn.Scale;

	readonly Dictionary<string, Entity> _targets = new( StringComparer.OrdinalIgnoreCase );

	void SpawnEntities()
	{
		_targets.Clear();
		foreach ( var e in _bsp.Entities )
		{
			var name = e.TargetName;
			if ( !string.IsNullOrEmpty( name ) ) _targets.TryAdd( name, e );
		}

		foreach ( var e in _bsp.Entities.Skip( 1 ) )
		{
			try
			{
				SpawnEntity( e );
			}
			catch ( Exception ex )
			{
				Log.Trace( $"[{_game.Ident}] {_path}: failed to spawn {e}: {ex.Message}" );
			}
		}
	}

	Entity FindTargetEntity( string name ) => !string.IsNullOrEmpty( name ) && _targets.TryGetValue( name, out var e ) ? e : null;

	static Vector3 Pos( Entity e ) =>  e.Origin ;

	GameObject NewEntityObject( Entity e, string fallbackName = null )
	{
		var go = new GameObject( true, e.ClassName ?? fallbackName ?? "entity" );
		if ( !string.IsNullOrEmpty( e.TargetName ) || !string.IsNullOrEmpty( e.Target ) )
		{
			var id = go.AddComponent<Id3Entity>();
			id.ClassName = e.ClassName;
			id.TargetName = e.TargetName;
			id.Target = e.Target;
		}
		return go;
	}

	static string[] SpawnClasses =
	[
		"info_player_start",
		"info_player_deathmatch",
		"info_player_checkpoint",

		"team_CTF_redplayer",
		"team_CTF_blueplayer",
		"team_CTF_redspawn",
		"team_CTF_bluespawn",

		"info_player_duel",
		"info_player_siegeteam1",
		"info_player_siegeteam2",
	];

	bool IsSpawnClass( string cls )
	{
		if ( string.IsNullOrEmpty( cls ) ) return false;
		if ( SpawnClasses.Contains( cls ) ) return true;
		// Call of Duty: mp_deathmatch_spawn, mp_teamdeathmatch_spawn, mp_searchanddestroy_spawn_allied ...
		return _game.Profile.CallOfDuty && cls.StartsWith( "mp_", StringComparison.OrdinalIgnoreCase ) && cls.Contains( "_spawn", StringComparison.OrdinalIgnoreCase );
	}

	void SpawnEntity( Entity e )
	{
		var cls = e.ClassName ?? "";

		if ( IsSpawnClass( cls ) )
		{
			var go = NewEntityObject( e );
			go.WorldPosition = Pos( e ) + Vector3.Up * SpawnHeightOffset;
			go.WorldRotation = Rotation.FromYaw( e.Angles.y );
			go.AddComponent<SpawnPoint>();
			return;
		}

		switch ( cls.ToLowerInvariant() )
		{
			case "info_player_intermission":
			case "info_intermission":
			case "mp_global_intermission":
			{
				var go = NewEntityObject( e );
				go.WorldPosition = Pos( e );
				var target = FindTargetEntity( e.Target );
				go.WorldRotation = target is not null
					? Rotation.LookAt( (Pos( target ) - Pos( e )).Normal )
					: Convert3.Angles( e.Angles );
				go.Tags.Add( "map_preview" );
				return;
			}

			case "target_speaker":
				SpawnSpeaker( e );
				return;

			case "misc_portal_surface":
				SpawnPortalView( e );
				return;

			// logic with no brush (g_target.c, g_trigger.c, g_misc.c): fires its targets now, later or on a clock
			case "target_relay":
			case "target_delay":
			case "func_timer":
			case "trigger_always":
			{
				var go = NewEntityObject( e );
				go.WorldPosition = Pos( e );
				var relay = go.AddComponent<Q3Relay>();
				relay.Target = e.Target;
				int flags = e.Int( "spawnflags" );
				relay.Kind = cls.ToLowerInvariant() switch { "target_delay" => Q3Relay.RelayKind.Delay, "func_timer" => Q3Relay.RelayKind.Timer, "trigger_always" => Q3Relay.RelayKind.Always, _ => Q3Relay.RelayKind.Relay };
				relay.Wait = relay.Kind == Q3Relay.RelayKind.Timer ? e.Float( "wait", 1 ) : e.Float( "delay", e.Float( "wait", 1 ) );
				relay.Random = e.Float( "random", 0 );
				relay.StartOn = relay.Kind == Q3Relay.RelayKind.Timer && (flags & 1) != 0;
				relay.PickOne = relay.Kind == Q3Relay.RelayKind.Relay && (flags & 4) != 0;
				return;
			}

			case "target_give":
			case "target_remove_powerups":
			case "target_print":
			{
				var go = NewEntityObject( e );
				go.WorldPosition = Pos( e );
				var target = go.AddComponent<Q3Target>();
				target.Target = e.Target;
				target.Message = e.Get( "message" );
				target.Kind = cls.ToLowerInvariant() switch { "target_give" => Q3Target.TargetKind.Give, "target_remove_powerups" => Q3Target.TargetKind.RemovePowerups, _ => Q3Target.TargetKind.Print };
				return;
			}

			case "shooter_rocket":
			case "shooter_grenade":
			case "shooter_plasma":
			{
				var go = NewEntityObject( e );
				go.WorldPosition = Pos( e );
				var shooter = go.AddComponent<Q3Shooter>();
				shooter.Game = _game.Key;
				shooter.Weapon = cls.ToLowerInvariant() switch { "shooter_grenade" => "weapon_grenadelauncher", "shooter_plasma" => "weapon_plasmagun", _ => "weapon_rocketlauncher" };
				shooter.Direction = e.MoveDir;
				if ( FindTargetEntity( e.Target ) is { } aim ) shooter.AimAt = Pos( aim );
				shooter.Spread = MathF.Sin( e.Float( "random", 1 ) * MathF.PI / 180 );
				return;
			}

			case "misc_model":
			case "misc_gamemodel":
			case "script_model":
			case "props_static":
			case "misc_turret":
				SpawnModelEntity( e, e.Get( "model" ) );
				return;
		}

		var item = cls.ToLowerInvariant();
		if ( item.StartsWith( "item_" ) || item.StartsWith( "weapon_" ) || item.StartsWith( "ammo_" ) || item.StartsWith( "holdable_" ) || item is "team_ctf_redflag" or "team_ctf_blueflag" )
		{
			var spot = NewEntityObject( e );
			spot.WorldPosition = Pos( e );
			var marker = spot.AddComponent<ItemSpot>();
			marker.ClassName = item;
			marker.Game = _game.Key;
			// spawnflags 1 is SUSPENDED: it hangs where the map puts it instead of falling to the floor (q3dm17's shards)
			marker.Suspended = int.TryParse( e.Get( "spawnflags" ), out var flags ) && (flags & 1) != 0;
			if ( float.TryParse( e.Get( "wait" ), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var wait ) && wait > 0 )
				marker.Wait = wait;
			ShowItem( spot, item );
			// keep going: games whose items have their own model still draw it below
		}

		int brushModel = e.BrushModel;
		if ( brushModel > 0 )
		{
			SpawnBrushEntity( e, brushModel );
			return;
		}

		// any other point entity with a model file (RTCW props, CoD script models etc.)
		var model = e.Get( "model" );
		if ( !string.IsNullOrEmpty( model ) && model[0] != '*' )
			SpawnModelEntity( e, model );
	}

	// ------------------------------------------------------------------ models

	string ModelResource( string model )
	{
		if ( string.IsNullOrEmpty( model ) ) return null;
		var m = PathUtil.Normalize( model );
		if ( m.StartsWith( "xmodel/" ) )
			return _game.Fs.Exists( m ) ? _game.FileResourcePath( m, ".vmdl" ) : null;
		if ( _game.Profile.CallOfDuty && !m.Contains( '.' ) && _game.Fs.Exists( "xmodel/" + m ) )
			return _game.FileResourcePath( "xmodel/" + m, ".vmdl" );

		if ( _game.Fs.Exists( m ) ) return _game.FileResourcePath( m, ".vmdl" );
		// md3 references are often swapped for .mdc in RTCW
		foreach ( var ext in new[] { ".md3", ".mdc", ".mds" } )
		{
			var alt = PathUtil.StripExtension( m ) + ext;
			if ( _game.Fs.Exists( alt ) ) return _game.FileResourcePath( alt, ".vmdl" );
		}
		return null;
	}

	GameObject SpawnModelEntity( Entity e, string model )
	{
		var resource = ModelResource( model );
		if ( resource is null ) return null;
		var m = Model.Load( resource );
		if ( m is null || m.IsError ) return null;

		var go = NewEntityObject( e );
		go.WorldPosition = Pos( e );
		go.WorldRotation = Convert3.Angles( e.Angles );

		float scale = e.Float( "modelscale", 1 );
		var scaleVec = e.Has( "modelscale_vec" ) ?  e.Vector( "modelscale_vec" )  : new Vector3( scale );
		if ( scaleVec != Vector3.One && scaleVec.x > 0 ) go.WorldScale = scaleVec;

		var renderer = go.AddComponent<ModelRenderer>();
		renderer.Model = m;
		return go;
	}

	/// <summary>A portal with a camera target shows what the camera sees.</summary>
	void SpawnPortalView( Entity e )
	{
		if ( FindTargetEntity( e.Target ) is not { } camera ) return;

		// the portal-shader surface closest to the entity
		var at = Pos( e );
		var best = 128f * W;
		BBox opening = default;
		Vector3 facing = default;
		foreach ( var surface in _bsp.Surfaces )
		{
			if ( surface.Shader < 0 || surface.Shader >= _bsp.Shaders.Length || surface.NumVerts < 3 ) continue;
			if ( surface.FirstVert < 0 || surface.FirstVert + surface.NumVerts > _bsp.Vertices.Length ) continue;
			if ( _game.Shaders.Find( _bsp.Shaders[surface.Shader].Name )?.IsPortal != true ) continue;

			var verts = new ArraySegment<BspVertex>( _bsp.Vertices, surface.FirstVert, surface.NumVerts );
			var bounds = BBox.FromPositionAndSize( verts[0].Position, 0 );
			var normal = Vector3.Zero;
			foreach ( var v in verts )
			{
				bounds = bounds.AddPoint( v.Position );
				normal += v.Normal;
			}
			var distance = (bounds.Center - at).Length;
			if ( distance >= best ) continue;
			best = distance;
			opening = bounds;
			facing = normal.WithZ( 0 ).Normal;
		}
		if ( facing.LengthSquared < 0.5f ) return;

		var go = NewEntityObject( e );
		// just behind the surface: the game draws portal_sfx's cloud layers over the view, which a sheet in front covered
		go.WorldPosition = opening.Center - facing * 6 * W;
		go.WorldRotation = Rotation.LookAt( facing );
		var view = go.AddComponent<PortalView>();
		view.CameraPosition = Pos( camera );
		view.CameraAngles = FindTargetEntity( camera.Target ) is { } aim
			? Rotation.LookAt( (Pos( aim ) - Pos( camera )).Normal ).Angles()
			: Convert3.Angles( camera.Angles ).Angles();
		var across = MathF.Max( opening.Size.x, opening.Size.y );
		view.HalfSize = new Vector2( across * 0.5f, opening.Size.z * 0.5f );
	}

	Dictionary<string, string> _itemModels;

	/// <summary>Quake 3 item entities carry no model: botfiles/items.c names one per class.</summary>
	void ShowItem( GameObject spot, string className )
	{
		if ( _itemModels is null )
		{
			_itemModels = new( StringComparer.OrdinalIgnoreCase );
			var items = BotFileReader.Load( _game.Fs.ReadText, "botfiles/items.c" );
			foreach ( var info in items?.Infos ?? [] )
			{
				if ( info.Name is not null && info.Fields.TryGetValue( "model", out var path ) )
					_itemModels[info.Name] = path;
			}
			// the bot item list leaves invisibility out
			_itemModels.TryAdd( "item_invis", "models/powerups/instant/invis.md3" );
		}

		if ( !_itemModels.TryGetValue( className, out var model ) || ModelResource( model ) is null ) return;
		// items.c names a few models with the wrong extension (ammo_rockets is "rocketam.dm3"): use the file that is there
		if ( !_game.Fs.Exists( PathUtil.Normalize( model ) ) ) model = PathUtil.StripExtension( model ) + ".md3";
		ItemBob.Attach( spot, _game, className, PathUtil.Normalize( model ) );
	}

	// ------------------------------------------------------------------ sounds

	SoundEvent BuildSoundEvent( string sound, bool loop = false, float volume = 1f, bool spatial = true )
	{
		if ( string.IsNullOrEmpty( sound ) || sound.StartsWith( "*" ) ) return null;
		var path = PathUtil.Normalize( sound );
		if ( !_game.Fs.Exists( path ) )
		{
			var alt = _game.Fs.FindWithExtension( PathUtil.StripExtension( path ), ".wav", ".mp3", ".ogg" );
			if ( alt is null ) return null;
			path = alt;
		}

		var file = SoundFile.Load( _game.FileResourcePath( path, ".vsnd", loop ? ".loop" : "" ) );
		if ( file is null ) return null;

		var ev = new SoundEvent
		{
			Sounds = [file],
			Volume = volume * Q3Settings.Volume,
			DistanceAttenuation = spatial,
			Distance = 1250f * W,
			OcclusionEnabled = false,
			ReverbEnabled = false,
		};
		ev.EmbeddedResource = new Sandbox.Resources.EmbeddedResource { ResourceCompiler = "embed" };
		return ev;
	}

	/// <summary>target_speaker: spawnflags LOOPED_ON 1, LOOPED_OFF 2, GLOBAL 4, ACTIVATOR 8.</summary>
	void SpawnSpeaker( Entity e )
	{
		int flags = e.Int( "spawnflags" );
		bool looped = (flags & 3) != 0;
		bool global = (flags & 4) != 0;
		var noise = e.Get( "noise" );
		// "*name.wav" is a player model's own sound; Sarge is the default model
		bool activator = noise?.StartsWith( "*" ) == true;
		if ( activator ) noise = $"sound/player/sarge/{noise[1..]}";

		var ev = BuildSoundEvent( noise, looped, e.Float( "volume", 255 ) > 1 ? e.Float( "volume", 255 ) / 255f : e.Float( "volume", 1 ), !global );
		if ( ev is null ) return;

		var go = NewEntityObject( e );
		go.WorldPosition = Pos( e );

		var point = go.AddComponent<SoundPointComponent>();
		point.SoundEvent = ev;
		point.Force2d = global;
		point.PlayOnStart = (flags & 1) != 0;

		// "wait" + "random": periodically repeating ambient sounds
		float wait = e.Float( "wait" );
		if ( !looped && wait > 0 && string.IsNullOrEmpty( e.TargetName ) )
		{
			float random = e.Float( "random" );
			point.PlayOnStart = true;
			point.Repeat = true;
			point.MinRepeatTime = MathF.Max( 0.1f, wait - random );
			point.MaxRepeatTime = wait + random;
		}

		if ( string.IsNullOrEmpty( e.TargetName ) ) return;

		var speaker = go.AddComponent<Speaker>();
		speaker.Looped = looped;
		speaker.On = point.PlayOnStart;
		speaker.AtActivator = activator || (flags & 8) != 0;
		speaker.CharacterSound = activator ? e.Get( "noise" )[1..] : null;
		speaker.Sound = ev;
	}

	SoundEvent FirstSound( params string[] candidates )
	{
		foreach ( var c in candidates )
		{
			var ev = BuildSoundEvent( c );
			if ( ev is not null ) return ev;
		}
		return null;
	}

	// ------------------------------------------------------------------ brush entities

	static readonly HashSet<string> InvisibleTriggers = new( StringComparer.OrdinalIgnoreCase )
	{
		"trigger_multiple", "trigger_once", "trigger_teleport", "trigger_push", "trigger_hurt",
		"trigger_always", "trigger_relay", "trigger_gravity", "trigger_objective_info", "trigger_flagonly",
		"trigger_use", "trigger_use_touch", "trigger_radius", "trigger_damage", "trigger_lookat",
		"trigger_disk", "trigger_friendlyfire", "trigger_aidoor", "trigger_concussive_dust", "trigger_heal",
		"trigger_ammo", "func_invisible_user", "func_areaportal", "func_clip", "func_cullgroup", "ai_trigger"
	};

	void SpawnBrushEntity( Entity e, int modelIndex )
	{
		if ( modelIndex >= _bsp.Models.Length ) return;
		var bspModel = _bsp.Models[modelIndex];
		var cls = (e.ClassName ?? "").ToLowerInvariant();

		var mins =  bspModel.Mins ;
		var maxs =  bspModel.Maxs ;
		var center = (mins + maxs) * 0.5f;
		var size = maxs - mins;

		// An entity with an origin key (an origin brush: door hinges, rotation axes, trains) has its brushes,
		// surfaces and bounds stored relative to that origin: q3map moves them there (AdjustBrushesForOrigin,
		// SetEntityOrigins) and the game adds the origin back. Other brush models are in world space; those pivot
		// around their centre.
		bool local = e.Has( "origin" );
		var worldOffset = local ? Pos( e ) : Vector3.Zero;

		// trigger volumes
		if ( cls.StartsWith( "trigger_" ) || InvisibleTriggers.Contains( cls ) )
		{
			SpawnTrigger( e, cls, modelIndex, mins + worldOffset, maxs + worldOffset, worldOffset );
			return;
		}

		// where the entity sits, and the point in the model's own coordinates that lands there
		var position = local ? worldOffset : center;
		var pivot = local ? Vector3.Zero : center;
		var model = GetBrushModel( modelIndex, pivot );
		// a mover with no solid brush can still carry a model2 (q3dm19's thruster jets)
		if ( model.ColliderModel is null && !e.Has( "model2" ) ) return;

		var go = NewEntityObject( e, $"*{modelIndex}" );
		go.WorldPosition = position;
		model.AddRenderers( go );
		// deformVertexes autosprite on every surface (q3tourney6_ctf's bullseye): the quad turns to face the viewer
		if ( bspModel.NumSurfaces > 0 && Enumerable.Range( bspModel.FirstSurface, bspModel.NumSurfaces ).All( si =>
			_game.Shaders.Find( _bsp.Shaders[_bsp.Surfaces[si].Shader].Name )?.Deforms.Any( d => d.Type == DeformType.AutoSprite ) == true ) )
			go.AddComponent<Q3AutoSprite>().Facing = _bsp.Surfaces[bspModel.FirstSurface].LightmapNormal.Normal;
		// model2: an md3 drawn with the brush model and moving with it, at the entity's origin (q3tourney6_ctf's pistons)
		if ( e.Get( "model2" ) is { Length: > 0 } model2 && ModelResource( model2 ) is { } path2 && Model.Load( path2 ) is { IsError: false } m2 )
		{
			var extra = new GameObject( go, true, "model2" ) { WorldPosition = worldOffset }; // unturned: a mover's angle is its direction (G_SetMovedir clears it)
			extra.AddComponent<ModelRenderer>().Model = m2;
		}
		ModelCollider collider = null;
		if ( model.ColliderModel is not null ) { collider = go.AddComponent<ModelCollider>(); collider.Model = model.ColliderModel; }

		switch ( cls )
		{
			case "func_door":
				if ( collider is not null ) collider.Static = false;
				AddDoor( go, e, MoverKind.Door, size, mins - pivot, maxs - pivot );
				go.AddComponent<Crusher>().Damage = e.Float( "dmg", 2 );
				break;

			case "func_door_rotating":
				if ( collider is not null ) collider.Static = false;
				AddRotatingDoor( go, e, mins - pivot, maxs - pivot );
				go.AddComponent<Crusher>().Damage = e.Float( "dmg", 2 );
				break;

			case "func_button":
				if ( collider is not null ) collider.Static = false;
				AddButton( go, e, size, mins - pivot, maxs - pivot );
				break;

			case "func_plat":
				if ( collider is not null ) collider.Static = false;
				AddPlat( go, e, size, mins - pivot, maxs - pivot );
				go.AddComponent<Crusher>().Damage = e.Float( "dmg", 2 );
				break;

			case "func_rotating":
			{
				if ( collider is not null ) collider.Static = false;
				float speed = e.Float( "speed", 100 );
				int flags = e.Int( "spawnflags" );
				var r = go.AddComponent<Rotating>();
				r.Speed = (flags & 4) != 0 ? new Angles( 0, 0, speed ) : (flags & 8) != 0 ? new Angles( speed, 0, 0 ) : new Angles( 0, speed, 0 );
				break;
			}

			case "func_bobbing":
			{
				if ( collider is not null ) collider.Static = false;
				int flags = e.Int( "spawnflags" );
				var b = go.AddComponent<Bobbing>();
				var lift = go.AddComponent<Crusher>(); lift.Kill = true;
				b.Height = e.Distance( "height", 32 );
				b.Period = e.Float( "speed", 4 );
				b.Phase = e.Float( "phase" );
				b.Axis = (flags & 1) != 0 ? Vector3.Forward : (flags & 2) != 0 ? Vector3.Left : Vector3.Up;
				break;
			}

			case "func_pendulum":
			{
				if ( collider is not null ) collider.Static = false;
				var blades = go.AddComponent<Crusher>(); blades.Kill = true;
				var p = go.AddComponent<Pendulum>();
				p.Amplitude = e.Float( "speed", 30 );
				p.Phase = e.Float( "phase" );
				float length = MathF.Max( MathF.Abs( mins.z - pivot.z ), 8 * W );
				p.Frequency = 1f / (MathF.PI * 2) * MathF.Sqrt( 800f * W / (3 * length) );
				break;
			}

			case "func_train":
			case "func_bobbing_train":
				if ( collider is not null ) collider.Static = false;
				AddTrain( go, e );
				go.AddComponent<Crusher>().Damage = e.Float( "dmg", 2 );
				break;

			default:
				if ( collider is not null ) collider.Static = true;
				break;
		}
	}

	/// <param name="mins">World-space bounds.</param>
	/// <param name="modelOffset">Where the model's own coordinates are in the world (its origin, for origin-brush models).</param>
	void SpawnTrigger( Entity e, string cls, int modelIndex, Vector3 mins, Vector3 maxs, Vector3 modelOffset = default )
	{
		if ( cls is not ("trigger_teleport" or "trigger_push" or "trigger_hurt" or "trigger_multiple" or "trigger_once") )
			return;

		var go = NewEntityObject( e, $"*{modelIndex}" );
		var center = (mins + maxs) * 0.5f;
		go.WorldPosition = center;

		// exact brush shape when possible, box otherwise
		var hulls = new List<List<Vector3>>();
		var bspModel = _bsp.Models[modelIndex];
		for ( int bi = bspModel.FirstBrush; bi < bspModel.FirstBrush + bspModel.NumBrushes; bi++ )
		{
			if ( bi < 0 || bi >= _bsp.Brushes.Length ) continue;
			var points = BrushPoints( _bsp.Brushes[bi], center - modelOffset );
			if ( points.Count >= 4 ) hulls.Add( points );
		}

		if ( hulls.Count > 0 )
		{
			var builder = Model.Builder.WithName( $"{WorldModelName}*{modelIndex}_trigger" );
			foreach ( var h in hulls ) builder.AddCollisionHull( h );
			var collider = go.AddComponent<ModelCollider>();
			collider.Model = Keep( builder.Create() );
			collider.IsTrigger = true;
		}
		else
		{
			var box = go.AddComponent<BoxCollider>();
			box.Scale = maxs - mins;
			box.IsTrigger = true;
		}
		go.Tags.Add( "trigger" );

		switch ( cls )
		{
			case "trigger_teleport":
			{
				var dest = FindTargetEntity( e.Target );
				if ( dest is null ) return;
				var tp = go.AddComponent<Teleporter>();
				tp.Destination = Pos( dest ) + Vector3.Up * (SpawnHeightOffset + W);
				tp.DestinationYaw = dest.Angles.y;
				tp.Sound = FirstSound( "sound/world/telein.wav", "sound/world/teleport.wav" );
				tp.OutSound = FirstSound( "sound/world/teleout.wav" );
				break;
			}

			case "trigger_push":
			{
				var pad = go.AddComponent<JumpPad>();
				var target = FindTargetEntity( e.Target );
				if ( target is not null )
				{
					pad.Target = Pos( target );
					pad.UseTarget = true;
				}
				else
				{
					pad.UseTarget = false;
					pad.Velocity =  e.MoveDir  * e.Distance( "speed", 1000 );
				}
				pad.Sound = FirstSound( "sound/world/jumppad.wav", "sound/world/bouncepad.wav" );
				break;
			}

			case "trigger_hurt":
			{
				int flags = e.Int( "spawnflags" );
				var hurt = go.AddComponent<Q3Hurt>();
				hurt.Damage = e.Float( "dmg", 5 );
				hurt.Rate = (flags & 16) != 0 ? 1f : 0.1f;
				hurt.On = (flags & 1) == 0;
				hurt.Toggle = (flags & 2) != 0;
				break;
			}

			default:
			{
				var relay = go.AddComponent<TriggerRelay>();
				relay.Target = e.Target;
				relay.Wait = cls == "trigger_once" ? 0 : e.Float( "wait", 0.5f );
				relay.Once = cls == "trigger_once";
				break;
			}
		}
	}

	static Vector3 MoveVector( Entity e, Vector3 size, float lipDefault )
	{
		var dir =  e.MoveDir ;
		float lip = e.Distance( "lip", lipDefault * e.Scale );
		var abs = new Vector3( MathF.Abs( dir.x ), MathF.Abs( dir.y ), MathF.Abs( dir.z ) );
		float distance = abs.x * size.x + abs.y * size.y + abs.z * size.z - lip;
		return dir * MathF.Max( distance, 0 );
	}

	void AddTouchTrigger( GameObject go, Mover mover, Vector3 localMins, Vector3 localMaxs, float expand, int thinAxis = -1 )
	{
		var trigger = new GameObject( go, true, "touch" );
		var mins = localMins;
		var maxs = localMaxs;
		if ( expand > 0 )
		{
			// Think_SpawnNewDoorTrigger: expand the thinnest horizontal axis
			var size = maxs - mins;
			int axis = thinAxis >= 0 ? thinAxis : (size.x < size.y ? 0 : 1);
			var grow = axis == 0 ? new Vector3( expand, 0, 0 ) : new Vector3( 0, expand, 0 );
			mins -= grow;
			maxs += grow;
		}
		trigger.LocalPosition = (mins + maxs) * 0.5f;
		var box = trigger.AddComponent<BoxCollider>();
		box.Scale = maxs - mins;
		box.IsTrigger = true;
		trigger.Tags.Add( "trigger" );
		trigger.AddComponent<MoverTrigger>().Mover = mover;
	}

	void AddDoor( GameObject go, Entity e, MoverKind kind, Vector3 size, Vector3 localMins, Vector3 localMaxs )
	{
		var door = go.AddComponent<Mover>();
		door.Kind = kind;
		door.Speed = e.Distance( "speed", 400 );
		door.Wait = e.Float( "wait", 2 );
		door.Move = MoveVector( e, size, 8 );
		int flags = e.Int( "spawnflags" );
		door.StartOpen = (flags & 1) != 0;
		door.Team = e.Get( "team" );
		door.Target = e.Target;

		if ( _game.Profile.ActivatedDoors )
		{
			// RTCW / ET func_door: START_OPEN 1, TOGGLE 2, CRUSHER 4, TOUCH 8
			door.Toggle = (flags & 2) != 0;
			if ( door.Toggle ) door.Wait = -1;
			SetDoorSounds( door, e );

			// used, not walked into, unless TOUCH; doors with a targetname wait to be triggered
			if ( (flags & 8) != 0 && string.IsNullOrEmpty( e.TargetName ) )
				AddTouchTrigger( go, door, localMins, localMaxs, 120 * W );
			return;
		}

		// Quake 3's door sounds (only Quake 3 ships these)
		door.StartSound = FirstSound( "sound/movers/doors/dr1_strt.wav" );
		door.StopSound = FirstSound( "sound/movers/doors/dr1_end.wav" );

		// doors with a targetname or health only open when triggered/shot (we let shootable doors open on touch)
		if ( string.IsNullOrEmpty( e.TargetName ) )
			AddTouchTrigger( go, door, localMins, localMaxs, 120 * W );
	}

	/// <summary>
	/// RTCW / ET func_door_rotating: spawnflags - TOGGLE 2, X_AXIS 4, Y_AXIS 8, REVERSE 16, FORCE 32, STAYOPEN 64,
	/// TAKE_KEY 128. They open with use and swing away from whoever opens them. ET's team doors ("allowteams")
	/// open for everyone, as there are no teams here; doors locked or driven by map scripts open normally.
	/// </summary>
	void AddRotatingDoor( GameObject go, Entity e, Vector3 localMins, Vector3 localMaxs )
	{
		var door = go.AddComponent<Mover>();
		door.Kind = MoverKind.RotatingDoor;
		float degrees = e.Float( "degrees", 90 );
		int flags = e.Int( "spawnflags" );
		if ( (flags & 16) != 0 ) degrees = -degrees;
		// SP_func_door_rotating: X_AXIS turns about roll, Y_AXIS about pitch, otherwise yaw
		door.Rotate = (flags & 4) != 0 ? new Angles( 0, 0, degrees ) : (flags & 8) != 0 ? new Angles( degrees, 0, 0 ) : new Angles( 0, degrees, 0 );
		door.Speed = e.Float( "speed", 100 );
		door.Wait = e.Float( "wait", 2 );
		door.Team = e.Get( "team" );
		door.Center = (localMins + localMaxs) * 0.5f;
		door.Toggle = (flags & (2 | 64)) != 0;
		if ( door.Toggle ) door.Wait = -1;

		if ( _game.Profile.ActivatedDoors )
		{
			door.SwingAway = true;
			SetDoorSounds( door, e );
			return;
		}

		// Quake 3 has no rotating doors of its own; use its door sounds
		door.StartSound = FirstSound( "sound/movers/doors/dr1_strt.wav" );
		door.StopSound = FirstSound( "sound/movers/doors/dr1_end.wav" );
		if ( string.IsNullOrEmpty( e.TargetName ) )
			AddTouchTrigger( go, door, localMins, localMaxs, 64 * W );
	}

	/// <summary>
	/// DoorSetSounds: "type" picks sound/movers/doors/door{type}_open, _endo, _close and _endc; 0 (the default) is silent.
	/// </summary>
	void SetDoorSounds( Mover door, Entity e )
	{
		int type = e.Int( "type" );
		if ( type <= 0 ) return;
		var prefix = $"sound/movers/doors/door{type}";
		door.StartSound = FirstSound( $"{prefix}_open.wav" );
		door.StopSound = FirstSound( $"{prefix}_endo.wav" );
		door.CloseStartSound = FirstSound( $"{prefix}_close.wav" );
		door.CloseStopSound = FirstSound( $"{prefix}_endc.wav" );
	}

	void AddButton( GameObject go, Entity e, Vector3 size, Vector3 localMins, Vector3 localMaxs )
	{
		var button = go.AddComponent<Mover>();
		button.Kind = MoverKind.Button;
		button.Speed = e.Distance( "speed", 40 );
		button.Wait = e.Float( "wait", 1 );
		button.Move = MoveVector( e, size, 4 );
		button.Target = e.Target;
		button.StartSound = FirstSound( "sound/movers/switches/butn2.wav", "sound/movers/switches/button1.wav" );
		// buttons with health are shot (q3tourney6_ctf's trap): any hit uses them, as G_Damage's die/pain does
		button.Health = e.Float( "health" );

		// buttons without health are touched
		if ( e.Float( "health" ) <= 0 )
			AddTouchTrigger( go, button, localMins - new Vector3( W ), localMaxs + new Vector3( W ), 0 );
	}

	void AddPlat( GameObject go, Entity e, Vector3 size, Vector3 localMins, Vector3 localMaxs )
	{
		var plat = go.AddComponent<Mover>();
		plat.Kind = MoverKind.Plat;
		plat.Speed = e.Distance( "speed", 200 );
		float lip = e.Distance( "lip", 8 );
		float height = e.Has( "height" ) ? e.Distance( "height" ) : size.z - lip;
		plat.Move = Vector3.Down * height;
		plat.StartSound = FirstSound( "sound/movers/plats/pt1_strt.wav" );
		plat.StopSound = FirstSound( "sound/movers/plats/pt1_end.wav" );

		// trigger on top of the plat (SpawnPlatTrigger: inset by 33 units, 8 above)
		var tmins = new Vector3( localMins.x + 33 * W, localMins.y + 33 * W, localMaxs.z );
		var tmaxs = new Vector3( localMaxs.x - 33 * W, localMaxs.y - 33 * W, localMaxs.z + 8 * W );
		if ( tmaxs.x <= tmins.x ) { tmins.x = (localMins.x + localMaxs.x) * 0.5f - 1; tmaxs.x = tmins.x + 2; }
		if ( tmaxs.y <= tmins.y ) { tmins.y = (localMins.y + localMaxs.y) * 0.5f - 1; tmaxs.y = tmins.y + 2; }
		AddTouchTrigger( go, plat, tmins, tmaxs, 0 );
	}

	void AddTrain( GameObject go, Entity e )
	{
		var train = go.AddComponent<Train>();
		train.Speed = e.Distance( "speed", 100 );
		train.StartOn = string.IsNullOrEmpty( e.TargetName );
		train.MoveSound = FirstSound( e.Get( "noise" ) );

		var visited = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var corner = FindTargetEntity( e.Target );
		while ( corner is not null && visited.Add( corner.TargetName ?? "" ) )
		{
			train.Path.Add( Pos( corner ) );
			train.Waits.Add( corner.Float( "wait" ) );
			train.Speeds.Add( corner.Distance( "speed" ) );
			corner = FindTargetEntity( corner.Target );
		}
	}

	static readonly Sandbox.Diagnostics.Logger Log = new( "idTech3" );
}
