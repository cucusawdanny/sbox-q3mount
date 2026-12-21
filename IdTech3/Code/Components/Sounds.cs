namespace IdTech3;

/// <summary>Sounds of the game, played at the loudness the player chose.</summary>
public static partial class Effects
{
	static readonly Dictionary<(string, string), SoundEvent> Sounds = new();

	/// <summary>A sound of the game at a place, looked up once.</summary>
	/// <summary>Play a sound of the game at the loudness the player chose.</summary>
	internal static SoundHandle Emit( SoundEvent sound, Vector3 at )
	{
		sound.Volume = Q3Settings.Volume;
		return Sandbox.Sound.Play( sound, at );
	}

	/// <summary>A sound that moves with what made it (a weapon's report stays with the shooter, as an entity sound in the game).</summary>
	internal static SoundHandle Play( string game, string path, GameObject follow, bool loop = false )
	{
		var handle = Play( game, path, follow.WorldPosition, loop );
		if ( handle is not null && follow.IsValid() )
		{
			handle.Parent = follow;
			handle.FollowParent = true;
		}
		return handle;
	}

	internal static SoundHandle Play( string game, string path, Vector3 at, bool loop = false )
	{
		if ( path is null ) return null;
		var key = loop ? path + ".loop" : path;
		if ( !Sounds.TryGetValue( (game, key), out var sound ) || !sound.IsValid() )
			Sounds[(game, key)] = sound = GameData.Find( game )?.PositionalSound( path, loop );
		return sound is null ? null : Emit( sound, at );
	}
}
