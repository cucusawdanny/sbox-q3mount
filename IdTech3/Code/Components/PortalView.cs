using static IdTech3.Q3Scale;
namespace IdTech3;

/// <summary>
/// The view through a Quake III portal (misc_portal_surface with a misc_portal_camera): a camera at
/// the far end drawn onto an oval just in front of the surface, inside its swirl.
/// </summary>
[Title( "idTech3 Portal View" ), Category( "idTech3" ), Icon( "preview" )]
public sealed class PortalView : Component
{
	static float Range => U( 1200 );
	const int Sides = 24;

	[Property] public Vector3 CameraPosition { get; set; }
	[Property] public Angles CameraAngles { get; set; }
	/// <summary>Half the width and height of the opening.</summary>
	[Property] public Vector2 HalfSize { get; set; }

	CameraComponent _camera;

	protected override void OnStart()
	{
		var picture = Texture.CreateRenderTarget().WithSize( 512, 512 ).Create();

		var eye = new GameObject( GameObject, true, "portal camera" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		eye.WorldPosition = CameraPosition;
		eye.WorldRotation = CameraAngles.ToRotation();
		_camera = eye.AddComponent<CameraComponent>();
		_camera.IsMainCamera = false;
		_camera.Priority = -10;
		_camera.FieldOfView = 90;
		_camera.ZNear = U( 4 );
		_camera.RenderTarget = picture;

		var sheet = new GameObject( GameObject, true, "portal sheet" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
		sheet.AddComponent<ModelRenderer>().Model = Model.Builder.AddMesh( Oval( Picture( picture ) ) ).Create();
		_sheet = sheet;
	}

	GameObject _sheet;

	/// <summary>One opaque, full bright stage of the map shader showing the camera's picture.</summary>
	Material Picture( Texture picture )
	{
		var material = Material.Create( $"q3portal_{GameObject.Id}", MaterialBuilder.ShaderPath );
		material.SetFeature( "F_ID3_BLEND", 0 );
		material.SetFeature( "F_RENDER_BACKFACES", 1 );
		material.Set( "g_flId3StageCount", 1f );
		material.Set( "g_vId3Params", new Vector4( 0, 128, 0, 1 ) );
		material.Set( "Stage0", picture );
		material.Set( "g_vS0Blend", new Vector4( 1, 0, 0, 1 ) ); // one, zero, no alpha test, clamped
		material.Set( "g_vS0Gen", new Vector4( 0, 1, 1, 1 ) );   // its own coordinates, identity colour
		return material;
	}

	Mesh Oval( Material material )
	{
		var vertices = new List<Vertex> { Point( 0, 0 ) };
		var indices = new List<int>();
		for ( int i = 0; i < Sides; i++ )
		{
			float angle = MathF.PI * 2 * i / Sides;
			vertices.Add( Point( MathF.Cos( angle ), MathF.Sin( angle ) ) );
			int here = i + 1, next = (i + 1) % Sides + 1;
			indices.AddRange( [0, here, next] );
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( vertices.Count, vertices );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = new BBox( new Vector3( -1, -HalfSize.x, -HalfSize.y ), new Vector3( 1, HalfSize.x, HalfSize.y ) );
		return mesh;
	}

	/// <summary>A point of the oval: x and y from -1 to 1, the viewer's left being -y.</summary>
	Vertex Point( float x, float y ) => new(
		new Vector3( 0, x * HalfSize.x * 0.72f, y * HalfSize.y * 0.76f ), Vector3.Forward, Vector3.Right,
		new Vector4( 0.5f + x * 0.5f, 0.5f - y * 0.5f, 0, 0 ) );

	protected override void OnUpdate()
	{
		// only worth drawing when someone is near
		if ( _camera.IsValid() && Scene.Camera.IsValid() )
			_camera.Enabled = (Scene.Camera.WorldPosition - WorldPosition).Length < Range;
		// a portal is one-sided: from behind the game shows the open hole, not the view (q3dm11)
		if ( _sheet.IsValid() && Scene.Camera.IsValid() )
			_sheet.Enabled = Vector3.Dot( Scene.Camera.WorldPosition - WorldPosition, WorldRotation.Forward ) > 0;
	}
}
