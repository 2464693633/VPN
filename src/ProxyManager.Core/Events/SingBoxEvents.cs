using Prism.Events;
using ProxyManager.Core.Models;

namespace ProxyManager.Core.Events;

public sealed class SingBoxStatusChangedEvent : PubSubEvent<SingBoxStatus>
{
}

public sealed class TrafficUpdatedEvent : PubSubEvent<TrafficInfo>
{
}

public sealed class SingBoxLogEvent : PubSubEvent<string>
{
}
