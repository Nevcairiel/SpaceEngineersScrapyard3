using System.Collections.Generic;

namespace Scrapyard.Engine.Content
{
    public enum OriginKind { BuiltIn, Direct, Profile, PoolProfile, ModDefaults, Extension }

    public struct ValueOrigin
    {
        public readonly OriginKind Kind;
        public readonly Where? Location;

        internal ValueOrigin(OriginKind kind, Where? location)
        {
            Kind = kind;
            Location = location;
        }
    }

    /// <summary>Origins of the inherited fields on a single structure, theme or slot.</summary>
    public sealed class ValueOrigins
    {
        private readonly Dictionary<string, ValueOrigin> _fields = new Dictionary<string, ValueOrigin>();
        private readonly ValueOrigin _profile;
        private readonly ValueOrigin _defaults;

        public ValueOrigin Declaration { get; private set; }
        public ValueOrigin this[string field] { get { return _fields[field]; } }

        internal ValueOrigins(Where declaration, Where? profile = null, bool fromPool = false, bool extension = false)
        {
            Declaration = new ValueOrigin(extension ? OriginKind.Extension : OriginKind.Direct, declaration);
            _profile = new ValueOrigin(fromPool ? OriginKind.PoolProfile : OriginKind.Profile, profile);
            _defaults = new ValueOrigin(OriginKind.ModDefaults, ValueResolver.DefaultsOf(declaration.Mod));
        }

        // All inputs are references or nullable value types. Empty lists, empty
        // strings, zero and false are explicit choices. Null alone falls through.
        internal T Pick<T>(string field, T direct, T profile = default(T), T defaults = default(T))
        {
            if ((object)direct != null)
            {
                _fields.Add(field, Declaration);
                return direct;
            }
            if ((object)profile != null)
            {
                _fields.Add(field, _profile);
                return profile;
            }
            _fields.Add(field, (object)defaults == null ? new ValueOrigin(OriginKind.BuiltIn, null) : _defaults);
            return defaults;
        }
    }
}
