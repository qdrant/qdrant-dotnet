namespace Qdrant.Client.Grpc;

/// <summary>
/// Selects whether to return the result of each point in every prefetch
/// </summary>
public partial class WithPrefetchScoresSelector
{
	/// <summary>
	/// Implicitly converts <see cref="bool"/> to a new instance of <see cref="WithPrefetchScoresSelector"/>
	/// </summary>
	/// <param name="enable">If <code>true</code> return the prefetch results of each point, if <code>false</code> then none</param>
	/// <returns>a new instance of <see cref="WithPrefetchScoresSelector"/></returns>
	public static implicit operator WithPrefetchScoresSelector(bool enable) => new() { Enable = enable };
}
