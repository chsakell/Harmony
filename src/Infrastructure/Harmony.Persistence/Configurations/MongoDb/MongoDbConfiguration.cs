using Harmony.Domain.Automation;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.IdGenerators;
using MongoDB.Bson.Serialization.Serializers;

namespace Harmony.Persistence.Configurations.MongoDb
{
    public class MongoDbConfiguration
    {
        // The registrations below are process-wide and throw when repeated, so they run once per process
        // (for example when tests start the same host more than once).
        private static readonly Lazy<bool> Configured = new(ConfigureOnce);

        public static void Configure() => _ = Configured.Value;

        private static bool ConfigureOnce()
        {
            var pack = new ConventionPack { new CamelCaseElementNameConvention() };
            ConventionRegistry.Register("camel case", pack, t => true);

            var objectSerializer = new ObjectSerializer(type => ObjectSerializer.DefaultAllowedTypes(type) || type.FullName.StartsWith("Harmony"));
            BsonSerializer.RegisterSerializer(objectSerializer);

            BsonClassMap.RegisterClassMap<AutomationTemplate>(cm =>
            {
                cm.AutoMap();
                cm.MapIdMember(c => c.Id).SetIdGenerator(StringObjectIdGenerator.Instance);
            });

            BsonClassMap.RegisterClassMap<Automation>(cm =>
            {
                cm.AutoMap();
                cm.MapIdMember(c => c.Id).SetIdGenerator(StringObjectIdGenerator.Instance);
            });

            return true;
        }
    }
}
