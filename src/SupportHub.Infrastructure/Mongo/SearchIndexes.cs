using MongoDB.Bson;

namespace SupportHub.Infrastructure.Mongo;

internal static class SearchIndexes
{
    public const string KnowledgeVector = "knowledge_vector";
    public const string KnowledgeText = "knowledge_text";

    public static BsonDocument KnowledgeVectorDefinition(int dimensions) => new()
    {
        ["fields"] = new BsonArray
        {
            new BsonDocument
            {
                ["type"] = "vector",
                ["path"] = "embedding",
                ["numDimensions"] = dimensions,
                ["similarity"] = "cosine",
                ["quantization"] = "scalar"
            },
            new BsonDocument { ["type"] = "filter", ["path"] = "source" },
            new BsonDocument { ["type"] = "filter", ["path"] = "spaceKey" }
        }
    };

    public static BsonDocument KnowledgeTextDefinition() => new()
    {
        ["mappings"] = new BsonDocument
        {
            ["dynamic"] = false,
            ["fields"] = new BsonDocument
            {
                ["title"] = new BsonDocument("type", "string"),
                ["text"] = new BsonDocument("type", "string")
            }
        }
    };
}
