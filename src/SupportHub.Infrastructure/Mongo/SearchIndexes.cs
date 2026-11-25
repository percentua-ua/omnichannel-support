using MongoDB.Bson;

namespace SupportHub.Infrastructure.Mongo;

internal static class SearchIndexes
{
    public const string KnowledgeVector = "knowledge_vector";
    public const string KnowledgeText = "knowledge_text";

    /// <summary>
    /// True when a listed <c>knowledge_vector</c> index (<c>$listSearchIndexes</c> output) has a vector field
    /// whose size differs from <paramref name="dimensions"/> (KNW-020).
    /// </summary>
    public static bool VectorIndexNeedsUpdate(BsonDocument listedIndex, int dimensions)
    {
        var definition = listedIndex.GetValue("latestDefinition", null) as BsonDocument
                         ?? listedIndex.GetValue("definition", null) as BsonDocument;
        if (definition?.GetValue("fields", null) is not BsonArray fields)
        {
            return false;
        }

        return fields.OfType<BsonDocument>()
            .Where(field => field.GetValue("type", "").ToString() == "vector")
            .Any(field => field.GetValue("numDimensions", dimensions).ToInt32() != dimensions);
    }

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
