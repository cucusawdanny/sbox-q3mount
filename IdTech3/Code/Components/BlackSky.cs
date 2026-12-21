using Sandbox;

namespace IdTech3;

/// <summary>A map whose sky is plain black (blacksky): the camera clears to black where the sky would be.</summary>
[Title( "idTech3 Black Sky" ), Category( "idTech3" ), Icon( "dark_mode" )]
public sealed class Q3BlackSky : Component
{
	protected override void OnUpdate()
	{
		if ( Scene.Camera is not { } cam ) return;
		cam.BackgroundColor = Color.Black;
		cam.ClearFlags = ClearFlags.All;
	}
}
