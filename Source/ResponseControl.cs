using HLML;

public sealed class ResponseControl {
    internal Settings settings=new Settings();
    public void Configure(string file){settings=Settings.Read(file);}
    public int Target(int role,int original){
        return role>=1&&role<=3?settings.Counts[role-1]:original;
    }
    public float Delay(float seconds){return settings.Wait(seconds);}
    public string Summary{get{return string.Format("fire={0}, ambulances={1}, police={2}, factor={3}, maxWait={4}s, air={5}, roads={6}, gap={7}s",
        settings.Value(0),settings.Value(1),settings.Value(2),settings.Value(3),settings.Value(4),settings.Value(5),settings.Value(6),settings.Value(7));}}
}
