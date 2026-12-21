using FluentAssertions;
using Grpc.Core;
using Qdrant.Client.Grpc;
using Xunit;

namespace Qdrant.Client;

[Collection("Qdrant")]
public class CollectionTests : IAsyncLifetime
{
	private readonly QdrantClient _client;

	public CollectionTests(QdrantFixture qdrantFixture) => _client = qdrantFixture.CreateClient();

	[Fact]
	public async Task CreateCollection()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		Assert.Contains(await _client.ListCollectionsAsync(), c => c == "collection_1");
	}

	[Fact]
	public async Task CreateCollection_for_existing_collection()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		await Assert.ThrowsAsync<RpcException>(
			() => _client.CreateCollectionAsync("collection_1",
				new VectorParams { Size = 4, Distance = Distance.Cosine }));
	}

	[Fact]
	public async Task RecreateCollection()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		await _client.RecreateCollectionAsync(
			"collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		Assert.Contains(await _client.ListCollectionsAsync(), c => c == "collection_1");
	}

	[Fact]
	public async Task RecreateCollection_with_no_existing_collection()
	{
		await _client.RecreateCollectionAsync(
			"collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		Assert.Contains(await _client.ListCollectionsAsync(), c => c == "collection_1");
	}

	[Fact]
	public async Task ListCollections()
	{
		Assert.Empty(await _client.ListCollectionsAsync());

		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateCollectionAsync("collection_2", new VectorParams { Size = 4, Distance = Distance.Cosine });

		var collections = await _client.ListCollectionsAsync();

		Assert.Collection(
			collections.OrderBy(c => c),
			c => c.Should().Be("collection_1"),
			c => c.Should().Be("collection_2"));
	}

	[Fact]
	public async Task DeleteCollection()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.DeleteCollectionAsync("collection_1");

		Assert.Empty(await _client.ListCollectionsAsync());
	}

	[Fact]
	public Task Delete_with_missing_collection()
		=> Assert.ThrowsAsync<QdrantException>(() => _client.DeleteCollectionAsync("collection_1"));

	[Fact]
	public async Task UpdateCollection()
	{
		await _client.CreateCollectionAsync("collection_1",
			new VectorParams { Size = 4, Distance = Distance.Cosine, Memory = Memory.Cold });

		await _client.UpdateCollectionAsync("collection_1", new VectorParamsDiff { Memory = Memory.Cached });
	}

	[Fact]
	public async Task CreateCollection_with_id_tracker()
	{
		await _client.CreateCollectionAsync(new CreateCollection
		{
			CollectionName = "collection_1",
			VectorsConfig = new VectorsConfig { Params = new VectorParams { Size = 4, Distance = Distance.Cosine } },
			IdTracker = new IdTrackerParams { Memory = Memory.Cached }
		});

		var info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.Params.IdTracker.Memory.Should().Be(Memory.Cached);
		info.CreatedAt.Should().NotBeNull();
	}

	[Fact]
	public async Task CreateCollection_with_indexing_and_rescoring()
	{
		await _client.CreateCollectionAsync(new CreateCollection
		{
			CollectionName = "collection_1",
			VectorsConfig = new VectorsConfig { Params = new VectorParams { Size = 4, Distance = Distance.Cosine } },
			HnswConfig = new HnswConfigDiff
			{
				IndexingAlgorithm = IndexingAlgorithm.Hnsw,
				IndexingEffort = IndexingEffort.High
			},
			RescoringStrategy = RescoringStrategy.RescoringBySegment
		});

		var info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.HnswConfig.IndexingAlgorithm.Should().Be(IndexingAlgorithm.Hnsw);
		info.Config.HnswConfig.IndexingEffort.Should().Be(IndexingEffort.High);
		info.Config.RescoringStrategy.Should().Be(RescoringStrategy.RescoringBySegment);

		await _client.UpdateCollectionAsync(new UpdateCollection
		{
			CollectionName = "collection_1",
			RescoringStrategy = RescoringStrategy.RescoringByShard
		});

		info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.RescoringStrategy.Should().Be(RescoringStrategy.RescoringByShard);
	}

	[Fact]
	public async Task CreateCollection_with_rescoring_strategy()
	{
		await _client.CreateCollectionAsync(
			"collection_1",
			new VectorParams { Size = 4, Distance = Distance.Cosine },
			rescoringStrategy: RescoringStrategy.RescoringBySegment,
			hnswConfig: new HnswConfigDiff { IndexingEffort = IndexingEffort.Low },
			strictModeConfig: new StrictModeConfig { Enabled = true, RequireTenantFilter = true });

		var info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.RescoringStrategy.Should().Be(RescoringStrategy.RescoringBySegment);
		info.Config.HnswConfig.IndexingEffort.Should().Be(IndexingEffort.Low);
		info.Config.StrictModeConfig.RequireTenantFilter.Should().BeTrue();
		info.Config.Metadata.Should().BeEmpty();

		await _client.UpdateCollectionAsync("collection_1", RescoringStrategy.RescoringByShard);
		info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.RescoringStrategy.Should().Be(RescoringStrategy.RescoringByShard);

		// Auto is not reported in collection info.
		await _client.UpdateCollectionAsync("collection_1", RescoringStrategy.RescoringAuto,
			metadata: new Dictionary<string, Value> { ["owner"] = "dotnet" });
		info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.HasRescoringStrategy.Should().BeFalse();
		info.Config.Metadata["owner"].Should().Be((Value)"dotnet");
	}

	[Fact]
	public async Task RecreateCollection_with_rescoring_strategy()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		await _client.RecreateCollectionAsync(
			"collection_1",
			new VectorParamsMap { Map = { ["image"] = new VectorParams { Size = 4, Distance = Distance.Dot } } },
			RescoringStrategy.RescoringBySegment,
			metadata: new Dictionary<string, Value> { ["owner"] = "dotnet" });

		var info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.RescoringStrategy.Should().Be(RescoringStrategy.RescoringBySegment);
		info.Config.Params.VectorsConfig.ParamsMap.Map.Should().ContainKey("image");
		info.Config.Metadata["owner"].Should().Be((Value)"dotnet");
	}

	[Fact]
	public async Task RecreateCollection_with_id_tracker()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		await _client.RecreateCollectionAsync(new CreateCollection
		{
			CollectionName = "collection_1",
			VectorsConfig = new VectorsConfig { Params = new VectorParams { Size = 4, Distance = Distance.Cosine } },
			IdTracker = new IdTrackerParams { Memory = Memory.Pinned }
		});

		var info = await _client.GetCollectionInfoAsync("collection_1");
		info.Config.Params.IdTracker.Memory.Should().Be(Memory.Pinned);
	}

	[Fact]
	public async Task UpdateCollection_with_no_changes()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.UpdateCollectionAsync("collection_1");
	}

	[Fact]
	public async Task GetInfo()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });

		var info = await _client.GetCollectionInfoAsync("collection_1");

		info.Status.Should().Be(CollectionStatus.Green);
		// TODO: Complete
	}

	[Fact]
	public async Task GetInfo_with_missing_collection()
	{
		// TODO: Possibly translate this RpcException to a QdrantException (as e.g. Delete throws)
		var exception = await Assert.ThrowsAsync<RpcException>(() => _client.GetCollectionInfoAsync("collection_1"));
		exception.StatusCode.Should().Be(StatusCode.NotFound);
	}

	[Fact]
	public async Task CollectionExists()
	{
		Assert.False(await _client.CollectionExistsAsync("collection_1"));

		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		Assert.True(await _client.CollectionExistsAsync("collection_1"));

		await _client.DeleteCollectionAsync("collection_1");
		Assert.False(await _client.CollectionExistsAsync("collection_1"));
	}

	[Fact]
	public async Task CreateAlias()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateAliasAsync("alias_1", "collection_1");
	}

	[Fact]
	public async Task ListAliases()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateAliasAsync("alias_1", "collection_1");
		await _client.CreateAliasAsync("alias_2", "collection_1");

		var aliasDescriptions = await _client.ListAliasesAsync();

		Assert.Collection(
			aliasDescriptions.OrderBy(d => d.AliasName),
			d =>
			{
				d.AliasName.Should().Be("alias_1");
				d.CollectionName.Should().Be("collection_1");
			},
			d =>
			{
				d.AliasName.Should().Be("alias_2");
				d.CollectionName.Should().Be("collection_1");
			});
	}

	[Fact]
	public async Task ListCollectionAliases()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateAliasAsync("alias_1", "collection_1");
		await _client.CreateAliasAsync("alias_2", "collection_1");

		var aliases = await _client.ListCollectionAliasesAsync("collection_1");

		Assert.Collection(
			aliases.OrderBy(a => a),
			a => a.Should().Be("alias_1"),
			a => a.Should().Be("alias_2"));
	}

	[Fact]
	public async Task RenameAlias()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateAliasAsync("alias_1", "collection_1");

		await _client.RenameAliasAsync("alias_1", "alias_2");

		var aliases = await _client.ListCollectionAliasesAsync("collection_1");

		Assert.Single(aliases).Should().Be("alias_2");
	}

	[Fact]
	public async Task DeleteAlias()
	{
		await _client.CreateCollectionAsync("collection_1", new VectorParams { Size = 4, Distance = Distance.Cosine });
		await _client.CreateAliasAsync("alias_1", "collection_1");

		await _client.DeleteAliasAsync("alias_1");

		Assert.Empty(await _client.ListCollectionAliasesAsync("collection_1"));
	}

	[Fact]
	public async Task CreateAndDeleteVector()
	{
		const string collectionName = "collection_1";

		await _client.CreateCollectionAsync(collectionName, new VectorParamsMap
		{
			Map = { ["vector_1"] = new() { Size = 4, Distance = Distance.Dot } }
		});

		await _client.CreateVectorNameAsync(new()
		{
			CollectionName = collectionName,
			VectorName = "vector_2",
			Wait = true,
			DenseConfig = new() { Size = 8, Distance = Distance.Cosine }
		});

		var info = await _client.GetCollectionInfoAsync(collectionName);
		var vectors = info.Config.Params.VectorsConfig.ParamsMap.Map;
		vectors.Should().HaveCount(2).And.ContainKeys("vector_1", "vector_2");

		await _client.DeleteVectorNameAsync(new()
		{
			CollectionName = collectionName,
			VectorName = "vector_2",
			Wait = true
		});

		info = await _client.GetCollectionInfoAsync(collectionName);
		vectors = info.Config.Params.VectorsConfig.ParamsMap.Map;
		vectors.Should().HaveCount(1).And.ContainKeys("vector_1");
	}


	public async Task InitializeAsync()
	{
		foreach (var collection in await _client.ListCollectionsAsync())
		{
			await _client.DeleteCollectionAsync(collection);
		}
	}

	public Task DisposeAsync() => Task.CompletedTask;
}
