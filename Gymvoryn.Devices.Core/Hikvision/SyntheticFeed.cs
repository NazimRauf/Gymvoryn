using System.Threading.Channels;

namespace Gymvoryn.Devices.Core.Hikvision;

// Gymvoryn fixtures. Notifications only wake the durable history reader.
public sealed class SyntheticFeed
{
    private readonly Guid device;
    private readonly List<Scan> history=[];
    private readonly Channel<bool> notifications=Channel.CreateBounded<bool>(1);
    public SyntheticFeed(Guid device,SyntheticProfile profile)
    {
        if(device==Guid.Empty || profile is not (SyntheticProfile.HikvisionTerminal or SyntheticProfile.HikvisionController))
            throw new ArgumentException();
        this.device=device;
    }
    public void Emit(Scan observation)
    {
        if(observation.WallTime.Kind!=DateTimeKind.Unspecified || observation.WallTime==default ||
            string.IsNullOrWhiteSpace(observation.EventId) || observation.EventId.Length>128 ||
            string.IsNullOrWhiteSpace(observation.User) || observation.User.Length>64 ||
            !Enum.IsDefined(observation.Direction) || !Enum.IsDefined(observation.Method))throw new InvalidDataException();
        lock(history)
        {
            if(history.Count>=10000)throw new InvalidOperationException();
            history.Add(observation);
        }
        notifications.Writer.TryWrite(true);
    }

    public async Task<int> CatchUp(IPullJournal journal,CancellationToken token)
    {
        journal=journal.ForVendor("Hikvision");
        var position=await journal.Position(device,token);
        int end;
        lock(history)end=history.Count;
        if(position<0 || position>end)throw new InvalidDataException();
        var initial=(int)position;
        while(position<end)
        {
            token.ThrowIfCancellationRequested();
            Scan[] page;
            lock(history)page=history.Skip((int)position).Take(Math.Min(100,end-(int)position)).ToArray();
            await journal.Commit(device,position,page,true,token);
            position+=page.Length;
        }
        return end-initial;
    }

    public async Task Listen(IPullJournal journal,CancellationToken token)
    {
        while(true)
        {
            await CatchUp(journal,token);
            using var heartbeat=CancellationTokenSource.CreateLinkedTokenSource(token);
            heartbeat.CancelAfter(TimeSpan.FromSeconds(10));
            try{await notifications.Reader.ReadAsync(heartbeat.Token);}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){ }
        }
    }
}
