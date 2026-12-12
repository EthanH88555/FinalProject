using UnityEngine;

public enum PickupRunnerState { Ready, Running, Dead, Goal, Complete }

/// <summary>Deterministic swept collision simulation in UI units. Works while the world is paused.</summary>
public sealed class PickupChallenge
{
    public const float Width=1370,Height=430,HalfWidth=39,HalfHeight=15,ForwardSpeed=105,VerticalSpeed=260;
    public static readonly Rect[] Walls={new Rect(255,0,32,252),new Rect(475,180,32,250),new Rect(695,0,32,255),new Rect(915,180,32,250),new Rect(1135,0,32,236)};
    public static readonly Vector3[] Balls={new Vector3(380,22,1.5f),new Vector3(600,20,1.8f),new Vector3(820,23,1.35f),new Vector3(1040,21,1.7f)};
    public static readonly float[] BallHeights={80,350,80,350};
    public PickupRunnerState State {get;private set;}=PickupRunnerState.Ready;
    public float X {get;private set;}=64;
    public float Y {get;private set;}=Height/2;
    public float Time {get;private set;}
    public float RetryDelay {get;private set;}
    public int Mistakes {get;private set;}
    public string DeathReason {get;private set;}
    public bool Complete=>State==PickupRunnerState.Complete;
    public PickupChallenge Clone()=>(PickupChallenge)MemberwiseClone();
    public void Start(){if(State==PickupRunnerState.Ready)State=PickupRunnerState.Running;}
    public Vector2 BallPosition(int i)=>new Vector2(Balls[i].x,BallHeights[i]+Mathf.Sin(Time*Balls[i].z+i*1.3f)*35);
    public void Step(float dt,float vertical)
    {
        if(State==PickupRunnerState.Dead){RetryDelay-=Mathf.Max(0,dt);if(RetryDelay<=0){X=64;Y=Height/2;Time=0;State=PickupRunnerState.Running;}return;}
        if(State!=PickupRunnerState.Running)return;
        // Limit each integration step so a slow frame cannot tunnel through a wall or moving ball.
        dt=Mathf.Clamp(dt,0,.12f);int count=Mathf.Max(1,Mathf.CeilToInt(dt*180));float h=dt/count;
        for(int k=0;k<count;k++){
            X+=ForwardSpeed*h;Y+=Mathf.Clamp(vertical,-1,1)*VerticalSpeed*h;Time+=h;
            if(Y-HalfHeight<0||Y+HalfHeight>Height){Die("碰到上下邊界");return;}
            var body=new Rect(X-HalfWidth,Y-HalfHeight,HalfWidth*2,HalfHeight*2);
            foreach(var wall in Walls)if(body.Overlaps(wall)){Die("撞上牆壁");return;}
            for(int i=0;i<Balls.Length;i++){
                var p=BallPosition(i);float dx=p.x-Mathf.Clamp(p.x,body.xMin,body.xMax),dy=p.y-Mathf.Clamp(p.y,body.yMin,body.yMax);
                if(dx*dx+dy*dy<Balls[i].y*Balls[i].y){Die("撞上紅球");return;}
            }
            if(X>=Width-65){X=Width-65;State=PickupRunnerState.Goal;return;}
        }
    }
    void Die(string reason){DeathReason=reason;Mistakes++;RetryDelay=.7f;State=PickupRunnerState.Dead;}
    public bool Confirm(){if(State!=PickupRunnerState.Goal)return false;State=PickupRunnerState.Complete;return true;}
}
