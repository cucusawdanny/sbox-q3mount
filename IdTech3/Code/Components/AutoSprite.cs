namespace IdTech3;

/// <summary>deformVertexes autosprite: a flat quad that always faces the viewer, turning about its middle.</summary>
[Title( "idTech3 Auto Sprite" ), Category( "idTech3" ), Icon( "flip" )]
public sealed class Q3AutoSprite : Component
{
	/// <summary>The way the quad faces as the map built it.</summary>
	[Property] public Vector3 Facing { get; set; } = Vector3.Forward;
	/// <summary>The quad's middle in the entity's own space: it turns about that, not the entity origin.</summary>
	[Property] public Vector3 Middle { get; set; }
	Vector3? _home;

	protected override void OnPreRender()
	{
		if ( Scene.Camera is not { } cam || Facing.LengthSquared < 0.5f ) return;
		if ( _home is null )
		{
			_home = WorldPosition;
			// no middle given: the drawn quad's own middle, measured before it first turns
			if ( Middle.LengthSquared < 0.01f && GetComponentInChildren<ModelRenderer>()?.Model is { } m && m.Bounds.Size.LengthSquared > 0.01f ) Middle = WorldRotation.Inverse * (WorldTransform.PointToWorld( m.Bounds.Center ) - WorldPosition);
		}
		var middle = _home.Value + Middle;
		var to = (cam.WorldPosition - middle).Normal;
		if ( to.LengthSquared < 0.5f ) return;
		// the quad's own facing turned onto the line to the eye, its up kept as near world up as that allows
		var turn = Rotation.LookAt( to, Vector3.Up ) * Rotation.LookAt( Facing, Vector3.Up ).Inverse;
		WorldRotation = turn;
		WorldPosition = middle - turn * Middle;
	}
}
