using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

[InitializeOnLoad]
public static class DeliveryPickupPlayCheck
{
    const string Work="Library/DeliveryLevelWork",Key="CCU.RunnerRevisionQA",Images="C:/Users/User/Documents/UnityBackups/RunnerRevision_20261209/Previews/";
    static double next;static float[] plan;static Vector3 footStart;static int route;
    sealed class Node {public PickupChallenge model;public Node previous;public float input;}
    static DeliveryPickupPlayCheck(){EditorApplication.update+=Tick;}
    static int Stage {get=>SessionState.GetInt(Key,0);set{SessionState.SetInt(Key,value);SessionState.SetFloat(Key+"time",(float)EditorApplication.timeSinceStartup);}}
    static float Elapsed=>(float)EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"time",0);
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    static void Shot(string name)=>ScreenCapture.CaptureScreenshot(Images+name+".png");
    static float[] Solve()
    {
        var start=new PickupChallenge();start.Start();var nodes=new Dictionary<int,Node>{{0,new Node{model=start}}};
        for(int frame=0;frame<850;frame++){
            var frontier=new Dictionary<int,Node>();
            foreach(var node in nodes.Values)foreach(float input in new[]{-1f,0f,1f}){
                var copy=node.model.Clone();copy.Step(1f/60,input);if(copy.State==PickupRunnerState.Dead)continue;
                var added=new Node{model=copy,previous=node,input=input};
                if(copy.State==PickupRunnerState.Goal){var actions=new List<float>();for(var n=added;n.previous!=null;n=n.previous)actions.Add(n.input);actions.Reverse();return actions.ToArray();}
                int bin=Mathf.RoundToInt(copy.Y/3);if(!frontier.ContainsKey(bin))frontier.Add(bin,added);
            }
            Check(frontier.Count>0,"obstacle course must have a collision-free solution at frame "+frame);nodes=frontier;
        }
        throw new Exception("Runner solution not found");
    }
    static bool Move(DeliveryTraversal t,Vector3 point)
    {
        var d=point-t.Position;d.y=0;if(d.magnitude<.25f)return true;
        t.Walker.GetComponent<CharacterController>().Move(Vector3.ClampMagnitude(d,7*Time.deltaTime));return false;
    }
    static void Tick()
    {
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+.04;
        if(!File.Exists(Work+"/PickupQA.request")||File.Exists(Work+"/PickupQAResult.txt"))return;
        try{
            int stage=Stage;
            if(stage==0){
                if(Application.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
                if(!File.Exists(Work+"/BuildResult.txt")||!File.ReadAllText(Work+"/BuildResult.txt").StartsWith("PASS"))return;
                plan=Solve();
                var r=new PickupChallenge();Check(!r.Confirm(),"confirmation locked before finish");r.Start();for(int i=0;i<120&&r.State==PickupRunnerState.Running;i++)r.Step(1f/60,0);
                Check(r.State==PickupRunnerState.Dead&&r.Mistakes==1,"wall collision causes death");r.Step(.8f,0);Check(r.State==PickupRunnerState.Running&&r.X==64,"death resets to start");
                var edge=new PickupChallenge();edge.Start();for(int i=0;i<100&&edge.State==PickupRunnerState.Running;i++)edge.Step(1f/60,-1);Check(edge.State==PickupRunnerState.Dead,"upper boundary kills");
                var ball=new PickupChallenge();ball.Start();typeof(PickupChallenge).GetProperty(nameof(PickupChallenge.X)).SetValue(ball,380f);typeof(PickupChallenge).GetProperty(nameof(PickupChallenge.Y)).SetValue(ball,ball.BallPosition(0).y);ball.Step(.001f,0);Check(ball.State==PickupRunnerState.Dead&&ball.DeathReason=="撞上紅球","moving ball collision kills");
                var lane=new DeliveryLaneRule();Check(DeliveryLaneRule.IsWrongLane(new Vector3(3.5f,0,-210),Vector3.forward),"inner lane restricted");Check(!DeliveryLaneRule.IsWrongLane(new Vector3(7,0,-210),Vector3.forward),"curb lane allowed");Check(!DeliveryLaneRule.IsWrongLane(new Vector3(11.4f,0,25),Vector3.right),"parking exempt");Check(!DeliveryLaneRule.IsWrongLane(new Vector3(3,0,-240.5f),Vector3.right),"junction entry exempt");
                Check(!lane.Tick(true,.3f)&&lane.Tick(true,.36f)&&!lane.Tick(true,.1f)&&lane.Tick(true,3),"fine grace and cooldown");
                Directory.CreateDirectory(Images);File.WriteAllText(Work+"/RunnerRules.txt","PASS: solvable course, walls, bounds, retry, confirm gating and lane timing. Solution frames: "+plan.Length);
                Stage=1;EditorApplication.isPlaying=true;return;
            }
            Check(Elapsed<100,"timeout stage "+stage);if(!Application.isPlaying)return;var level=DeliveryLevel.Instance;if(!level||!level.Traversal||!level.Traversal.Parking)return;
            var tr=level.Traversal;var ui=level.Interaction;var traffic=TrafficSystem.Instance;var pause=UnityEngine.Object.FindAnyObjectByType<PauseMenu>();
            if(PauseMenu.IsPaused&&!PickupInteraction.IsOpen)pause.Resume();
            if(stage==1&&level.Run.State==DeliveryRunState.Riding){
                Check(level.config.vehicles==130&&traffic.ActiveVehicles>=100,"dense active traffic");Check(traffic.ActiveMainRoadVehicles>=45,"traffic concentrated on main road");
                foreach(var sound in UnityEngine.Object.FindObjectsByType<ThrottleSound>(FindObjectsSortMode.None))Check(!sound.enabled&&!sound.GetComponent<AudioSource>().isPlaying&&sound.GetComponent<AudioSource>().clip==null,"throttle music removed");
                Check(level.Bike.GetComponent<EngineAudio>().enabled,"engine audio retained");
                File.WriteAllText(Work+"/TrafficRevisionCounts.txt",traffic.ActiveVehicles+" active vehicles / "+traffic.ActiveMainRoadVehicles+" on main road");
                var game=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));game.position=new Rect(20,40,1100,700);game.Focus();
                traffic.enabled=false;level.Bike.StopForDelivery();level.Run.Start(10,60);level.Run.Hit(DeliveryImpact.Car,Time.time+100,true,false);
                var rb=level.Bike.GetComponent<Rigidbody>();rb.position=new Vector3(7,.03f,-236.4f);rb.rotation=Quaternion.identity;Stage=2;
            }
            else if(stage==2&&Elapsed>1){Shot("main-road-traffic");level.Bike.GetComponent<Rigidbody>().position=new Vector3(3.5f,.03f,-236.4f);Stage=3;}
            else if(stage==3&&Elapsed>1){Check(level.Lane.Penalties==1&&level.Run.Meals==9,"inner lane deducts exactly one meal");Shot("lane-violation");Stage=4;}
            else if(stage==4&&Elapsed>.8f){Check(level.Run.Meals==9,"no per-frame fines");level.Bike.GetComponent<Rigidbody>().position=new Vector3(7,.03f,-236.4f);Stage=5;}
            else if(stage==5&&Elapsed>.8f){
                Check(!level.Lane.IsWrong&&level.Run.Meals==9,"returning to curb lane stops penalty");
                var space=tr.Parking.spaces.Where(s=>s.position.x>0&&tr.Parking.IsFree(s)).OrderBy(s=>DeliveryTraversal.FlatDistance(s.position,level.Target.counterPoint)).First();
                level.Bike.GetComponent<Rigidbody>().position=space.position+Vector3.left*2;level.Bike.StopForDelivery();level.Run.Start(10,60);Stage=6;
            }
            else if(stage==6&&Elapsed>.3f){Check(tr.TryPark(),"parking still works");traffic.enabled=true;footStart=tr.Position;route=0;Stage=7;}
            else if(stage==7){
                var point=route==0?new Vector3(14,.2f,level.Target.counterPoint.z):level.Target.counterPoint+level.Target.counterForward*1.6f;
                if(Move(tr,point)){if(route++==0)return;Check(tr.TryTalk(),"walk and talk");ui.Confirm();Check(!tr.HasFood&&PickupInteraction.IsOpen,"cannot collect early");ui.StartRun();SessionState.SetFloat(Key+"clock",level.Run.Seconds);Stage=8;}
            }
            else if(stage==8){
                if(ui.Challenge.State==PickupRunnerState.Dead){Check(ui.Challenge.Mistakes>=1,"UI collision death");Shot("runner-death");Stage=9;}
            }
            else if(stage==9&&Elapsed>1){
                Check(ui.Challenge.State==PickupRunnerState.Running&&ui.Challenge.X<180,"UI automatic retry");Check(Mathf.Abs(level.Run.Seconds-SessionState.GetFloat(Key+"clock",0))<.02f,"road timer stays paused");
                ui.Cancel();ui.Begin();ui.StartRun();if(plan==null)plan=Solve();foreach(var input in plan)ui.Challenge.Step(1f/60,input);
                Check(ui.Challenge.State==PickupRunnerState.Goal&&!tr.HasFood,"finish reached but confirm still required");Stage=10;
            }
            else if(stage==10&&Elapsed>.3f){
                Shot("runner-finish");var button=ui.GetComponentsInChildren<Button>().First(b=>b.name=="ConfirmPickup");Check(button.interactable&&button.navigation.mode==Navigation.Mode.None,"finish enabled; arrow steering cannot change UI selection");Stage=11;
            }
            else if(stage==11&&Elapsed>.2f){ui.GetComponentsInChildren<Button>().First(b=>b.name=="ConfirmPickup").onClick.Invoke();Check(tr.HasFood&&!PickupInteraction.IsOpen&&Time.timeScale==1&&!DeliveryLevel.IsResult,"confirmed food, must return to bike");route=0;Stage=12;}
            else if(stage==12){
                var point=route==0?new Vector3(14,.2f,level.Target.counterPoint.z):route==1?new Vector3(14,.2f,footStart.z):footStart;
                if(Move(tr,point)){if(route++<2)return;Check(tr.TryMount()&&DeliveryLevel.IsResult&&level.Run.State==DeliveryRunState.Won,"mount original scooter and win");Stage=13;}
            }
            else if(stage==13&&Elapsed>.3f){
                File.WriteAllText(Work+"/PickupQAResult.txt","PASS\nSingle auto-forward course: walls/boundaries cause death, automatic retry, collision-free solvable route, goal-only confirmation, UI death/retry/confirm, world timer paused.\nThrottle music silent; engine retained. Dense main-road traffic verified. Inner-lane fine -1, grace/cooldown, correct lane and parking exemptions verified.\nPark, walk, collect, return, mount, win passed.\n"+File.ReadAllText(Work+"/TrafficRevisionCounts.txt"));Stage=0;EditorApplication.isPlaying=false;
            }
        }catch(Exception e){File.WriteAllText(Work+"/PickupQAResult.txt","FAILED\nStage "+Stage+"\n"+e);Debug.LogException(e);Stage=0;EditorApplication.isPlaying=false;}
    }
}
