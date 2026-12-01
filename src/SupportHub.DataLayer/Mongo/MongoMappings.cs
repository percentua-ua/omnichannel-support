using System.Linq.Expressions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;
using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Mongo;

internal static class MongoMappings
{
    private static readonly Lock Gate = new();
    private static bool _registered;

    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            var conventions = new ConventionPack
            {
                new CamelCaseElementNameConvention(),
                new IgnoreExtraElementsConvention(true),
                new EnumRepresentationConvention(BsonType.String)
            };
            ConventionRegistry.Register("SupportHub", conventions, type => type.Namespace?.StartsWith("SupportHub", StringComparison.Ordinal) == true);

            MapWithObjectId<Contact>(x => x.Id);
            MapWithObjectId<Conversation>(x => x.Id);
            MapWithObjectId<Message>(x => x.Id);
            MapWithObjectId<Draft>(x => x.Id);
            MapWithObjectId<Job>(x => x.Id);
            MapWithObjectId<KnowledgeDocument>(x => x.Id);

            _registered = true;
        }
    }

    private static void MapWithObjectId<T>(Expression<Func<T, string>> id) =>
        BsonClassMap.TryRegisterClassMap<T>(map =>
        {
            map.AutoMap();
            map.MapIdMember(id)
                .SetIdGenerator(StringObjectIdGenerator.Instance)
                .SetSerializer(new StringSerializer(BsonType.ObjectId));
        });
}
