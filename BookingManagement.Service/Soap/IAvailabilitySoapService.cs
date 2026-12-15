using System.Runtime.Serialization;
using CoreWCF;
using Grpc.Core;
using TicketCapacity.Grpc;

namespace BookingManagement.Service.Soap;

[ServiceContract(Namespace = "http://scm.university.edu/events/availability")]
public interface IAvailabilitySoapService
{
    [OperationContract]
    Task<AvailabilitySoapDto> GetResourceAvailabilityAsync(string resourceId);
}

[DataContract(Namespace = "http://scm.university.edu/events/availability")]
public sealed class AvailabilitySoapDto
{
    [DataMember] public string ResourceId { get; set; } = string.Empty;
    [DataMember] public int TotalCapacity { get; set; }
    [DataMember] public int AvailableCapacity { get; set; }
}

public sealed class AvailabilitySoapService(CapacityService.CapacityServiceClient grpcClient) : IAvailabilitySoapService
{
    public async Task<AvailabilitySoapDto> GetResourceAvailabilityAsync(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            throw new FaultException("ResourceId must not be empty.");

        try
        {
            var res = await grpcClient.GetAvailabilityAsync(new GetAvailabilityRequest { ResourceId = resourceId });
            return new AvailabilitySoapDto
            {
                ResourceId = res.ResourceId,
                TotalCapacity = res.TotalCapacity,
                AvailableCapacity = res.AvailableCapacity
            };
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            throw new FaultException($"Invalid resource ID '{resourceId}': {ex.Status.Detail}");
        }
        catch (RpcException ex)
        {
            throw new FaultException($"Capacity service error: {ex.Status.Detail}");
        }
    }
}
