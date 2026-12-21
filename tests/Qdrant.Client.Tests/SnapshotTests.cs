using FluentAssertions;
using Grpc.Core;
using Qdrant.Client.Grpc;
using Xunit;

namespace Qdrant.Client;

[Collection("Qdrant")]
public class SnapshotTests : IAsyncLifetime
{
	private readonly QdrantClient _client;

	public SnapshotTests(QdrantFixture qdrantFixture) => _client = qdrantFixture.CreateClient();

	[Fact]
	public async Task CreateSnapshot()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateSnapshotAsync("collection_1");
	}

	[Fact]
	public async Task DeleteSnapshot()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		var snapshotDescription = await _client.CreateSnapshotAsync("collection_1");
		await _client.DeleteSnapshotAsync("collection_1", snapshotDescription.Name);
	}

	[Fact]
	public async Task CreateAndDeleteSnapshot_without_wait()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		var description = await _client.CreateSnapshotAsync("collection_1", wait: false);
		description.Should().BeNull();

		var snapshots = await WaitForSnapshots(() => _client.ListSnapshotsAsync("collection_1"), 1);
		await _client.DeleteSnapshotAsync("collection_1", snapshots[0].Name, wait: false);
		await WaitForSnapshots(() => _client.ListSnapshotsAsync("collection_1"), 0);

		description = await _client.CreateSnapshotAsync("collection_1", wait: true);
		description.Should().NotBeNull();
		await _client.DeleteSnapshotAsync("collection_1", description!.Name, wait: true);
		(await _client.ListSnapshotsAsync("collection_1")).Should().BeEmpty();
	}

	[Fact]
	public async Task CreateAndDeleteFullSnapshot_without_wait()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		var description = await _client.CreateFullSnapshotAsync(wait: false);
		description.Should().BeNull();

		var snapshots = await WaitForSnapshots(() => _client.ListFullSnapshotsAsync(), 1);
		await _client.DeleteFullSnapshotAsync(snapshots[0].Name, wait: false);
		await WaitForSnapshots(() => _client.ListFullSnapshotsAsync(), 0);
	}

	private static async Task<IReadOnlyList<SnapshotDescription>> WaitForSnapshots(
		Func<Task<IReadOnlyList<SnapshotDescription>>> list, int count)
	{
		for (var i = 0; i < 100; i++)
		{
			var snapshots = await list();
			if (snapshots.Count == count)
				return snapshots;
			await Task.Delay(100);
		}

		throw new TimeoutException($"Expected {count} snapshots");
	}

	[Fact]
	public Task DeleteSnapshot_with_missing_snapshot() =>
		Assert.ThrowsAsync<RpcException>(() =>
			_client.DeleteSnapshotAsync("collection_1", "snapshot_1"));


	[Fact]
	public async Task ListSnapshots()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateSnapshotAsync("collection_1");
		// snapshots are timestamped named to second precision. Wait more than 1 second to ensure we get 2 snapshots
		await Task.Delay(TimeSpan.FromSeconds(2));
		await _client.CreateSnapshotAsync("collection_1");

		var snapshotDescriptions = await _client.ListSnapshotsAsync("collection_1");
		snapshotDescriptions.Should().HaveCount(2);
	}

	[Fact]
	public async Task CreateFullSnapshot()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateCollectionAsync("collection_2", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateFullSnapshotAsync();
	}

	[Fact]
	public async Task DeleteFullSnapshot()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateCollectionAsync("collection_2", new VectorParams { Size = 4, Distance = Distance.Cosine });
		var snapshotDescription = await _client.CreateFullSnapshotAsync();
		await _client.DeleteFullSnapshotAsync(snapshotDescription.Name);
	}

	[Fact]
	public Task DeleteFullSnapshot_with_missing_snapshot() =>
		Assert.ThrowsAsync<RpcException>(() => _client.DeleteFullSnapshotAsync("snapshot_1"));

	[Fact]
	public async Task ListFullSnapshots()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateCollectionAsync("collection_2", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateFullSnapshotAsync();
		// snapshots are timestamped named to second precision. Wait more than 1 second to ensure we get 2 snapshots
		await Task.Delay(TimeSpan.FromSeconds(2));
		await _client.CreateFullSnapshotAsync();

		var snapshotDescriptions = await _client.ListFullSnapshotsAsync();
		snapshotDescriptions.Should().HaveCount(2);
	}

	public async Task InitializeAsync()
	{
		foreach (var collection in await _client.ListCollectionsAsync())
		{
			var snapshotDescriptions = await _client.ListSnapshotsAsync(collection);
			foreach (var snapshot in snapshotDescriptions.Select(s => s.Name))
				await _client.DeleteSnapshotAsync(collection, snapshot);

			await _client.DeleteCollectionAsync(collection);
		}

		var fullSnapshotDescriptions = await _client.ListFullSnapshotsAsync();
		foreach (var snapshot in fullSnapshotDescriptions.Select(s => s.Name))
			await _client.DeleteFullSnapshotAsync(snapshot);
	}

	public Task DisposeAsync() => Task.CompletedTask;
}
