using IdTech3.Formats;

namespace IdTech3;

/// <summary>An image (tga, jpg, png, dds, iwi).</summary>
sealed class TextureLoader( GameData game, string path ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load() => game.CreateTexture( path );
}

/// <summary>
/// A flat picture standing in front of the spawn menu's camera: the game's own icon for a character, instead of a render of its model.
/// </summary>
sealed class IconModelLoader( GameData game, string image ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load()
	{
		var surface = new ModelSurface { Name = "icon", Shader = image };
		// 64 units square in the plane the menu's camera faces, picture's left to right along +Y
		(float y, float z, float u, float v)[] corners = [(-32, 0, 0, 1), (32, 0, 1, 1), (32, 64, 1, 0), (-32, 64, 0, 0)];
		foreach ( var c in corners ) surface.Vertices.Add( new ModelVertex { Position = new Vector3( 0, c.y, c.z ), Normal = Vector3.Forward, TexCoord = new Vector2( c.u, c.v ), W0 = 1 } );
		// both faces: the importer flips winding, and which way the camera sees it is not worth betting on
		surface.Indices.AddRange( [0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2] );
		var data = new ModelData { Name = "icon" };
		data.Surfaces.Add( surface );
		return ModelBuild.Build( Path, data, s => game.GetModelMaterial( s.Shader ) );
	}
}

/// <summary>An animMap's frames as one vertical strip, shared by every stage using the same frames.</summary>
sealed class AnimAtlasLoader( GameData game, IReadOnlyList<string> frames ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load() => game.CreateAnimAtlas( frames );
}

/// <summary>env/NAME_rt, _lf, _ft, _bk, _up, _dn as a cubemap.</summary>
sealed class SkyCubeLoader( GameData game, string box ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load() => TextureUtil.CreateSkyCube( game, box );
}

/// <summary>A shader script entry or implicit image shader, as a model-lit material.</summary>
sealed class MaterialLoader( GameData game, string shader ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load() => game.CreateModelMaterial( shader );
}

/// <summary>env/NAME_* six-sided skybox as a sky material (for SkyBox2D), using the registered cube.</summary>
sealed class SkyboxLoader( GameData game, string box ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load()
	{
		var cube = game.GetSkyCube( box );
		if ( cube is null ) return null;
		var material = Material.Create( Path, "sky" );
		material?.Set( "SkyTexture", cube );
		return material;
	}
}

/// <summary>wav (PCM, IMA/MS ADPCM, float, MP3-in-WAV), mp3 and ogg.</summary>
sealed class SoundLoader( GameData game, string path, bool loop ) : ResourceLoader<IdTech3Mount>
{
	protected override object Load() => SoundUtil.Load( game, path, Path, loop );
}

static class SoundUtil
{
	public static SoundFile Load( GameData game, string path, string name, bool loop )
	{
		var data = game.Read( path );
		if ( data is null || data.Length == 0 ) return null;

		var options = new SoundFile.LoadOptions { Loop = loop };

		switch ( PathUtil.Extension( path ) )
		{
			case ".mp3": return SoundFile.FromMp3( name, data, options );
			case ".ogg": return SoundFile.FromOgg( name, data, new SoundFile.LoadOptions { Loop = loop } );
		}

		var info = Wav.Parse( data );
		if ( info is null ) return null;

		switch ( info.Encoding )
		{
			case WavEncoding.Pcm:
				return SoundFile.FromWav( name, data, options );

			case WavEncoding.Mp3:
				return SoundFile.FromMp3( name, data.AsSpan( info.DataOffset, info.DataLength ), options );

			case WavEncoding.ImaAdpcm:
			case WavEncoding.MsAdpcm:
			case WavEncoding.Float:
			{
				return SoundFile.FromPcm( name, data, new SoundFile.PcmOptions { Loop = loop } );
			}

			default:
				return null;
		}
	}
}
