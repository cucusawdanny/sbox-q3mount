using Sandbox;

namespace IdTech3;

/// <summary>
/// The sandbox player without a Quake III body still bursts as the game's players do: a blow that leaves them below
/// -40 (GIB_HEALTH) throws gibs and blood instead of a ragdoll. A worn body (Q3PlayerModel) handles its own death.
/// </summary>
[Title( "idTech3 Player Gibs" ), Category( "idTech3" ), Icon( "scatter_plot" )]
public sealed class Q3PlayerGibs : Component, Component.IDamageable.IEvents
{
	[Property] public string Game { get; set; }

	void IDamageable.IEvents.OnDying( IDamageable.DyingEvent e )
	{
		if ( !Q3Settings.Gibs || e.Victim is not { } victim || victim.Components.Get<PlayerController>() is null ) return;
		if ( victim.Components.Get<Q3PlayerModel>() is { Dressed: true } ) return;
		float health = 100;
		foreach ( var c in victim.Components.GetAll( FindMode.EverythingInSelf ) )
			if ( Sandbox.Game.TypeLibrary.GetType( c.GetType() )?.GetProperty( "Health" ) is { } p && p.GetValue( c ) is float h ) { health = h; break; }
		if ( health > Bot.GibHealth ) return;
		e.CreateRagdoll = false;
		Effects.Gibs( Game, victim.WorldPosition + Vector3.Up * Q3Scale.U( 40 ) );
	}
}
