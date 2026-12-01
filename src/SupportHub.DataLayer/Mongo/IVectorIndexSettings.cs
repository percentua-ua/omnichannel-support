namespace SupportHub.DataLayer.Mongo;

/// <summary>Size and model of the vectors stored in <c>knowledge_chunks</c>; the <c>knowledge_vector</c> index is created from it.</summary>
public interface IVectorIndexSettings
{
    string Model { get; }

    int Dimensions { get; }
}
