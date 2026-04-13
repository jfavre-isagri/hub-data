namespace HubData.Application.Abstractions;

public interface IContentInspector
{
    Task<ContentInspectionResult> InspectAsync(Stream content, CancellationToken cancellationToken);
}

public abstract class ContentInspectorBase : IContentInspector
{
    public abstract Task<ContentInspectionResult> InspectAsync(Stream content, CancellationToken cancellationToken);
}
