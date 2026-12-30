namespace CharacterBridge;

// Visits can overlap the lifetime of the dialogue UI on both sides.
// Only an existing binding can finish rendering during the exit interval.
internal sealed class TraderVisit
{
    string pending,leaving;
    long until;
    internal void Open(string id,long now)
    {
        leaving=null;
        pending=id;
        until=now+60000;
    }
    internal void Enter()
    {
        pending=leaving=null;
        until=0;
    }
    internal string Pending(long now)=>now<until?pending:null;
    internal void Exit(string id,long now)
    {
        if(id==null)return;
        pending=null;
        leaving=id;
        until=now+3000;
    }
    internal bool Finishing(string id,long now)=>id!=null && id==leaving && now<until;
}
