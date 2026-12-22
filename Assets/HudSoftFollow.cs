using UnityEngine;

// A delayed reference frame carries a user-selected offset, rather than chasing
// the panel's centre back to the middle of the view.
public class HudSoftFollow : MonoBehaviour
{
    public enum FollowMode { Soft, Quick, Fixed }
    public FollowMode Mode { get; private set; }
    public float Distance { get; private set; } = .65f;
    public float UserScale { get; private set; } = 1f;
    public Pose Offset { get; private set; } = new Pose(new Vector3(0,0,.65f),Quaternion.identity);
    public string ModeLabel => Mode==FollowMode.Soft?"SOFT FOLLOW":Mode==FollowMode.Quick?"QUICK FOLLOW":"FIXED HERE";
    public const float MinScale=.8f,MaxScale=1.5f;
    Transform view;
    Vector3 previousViewPosition;
    Quaternion referenceRotation;
    float outsideTime,pressFreezeTime,scalePerMeter=.0015f/1.8f,defaultScalePerMeter=.0015f/1.8f;
    bool moving;
    public void Initialize(Transform camera) { view=camera;referenceRotation=ViewRotation();previousViewPosition=view.position; }
    public void ConfigureScale(float perMeter,float distance){scalePerMeter=defaultScalePerMeter=perMeter;Distance=distance;Offset=new Pose(new Vector3(0,0,distance),Quaternion.identity);}
    public void SetMode(FollowMode value){Mode=value;outsideTime=pressFreezeTime=0;moving=false;SyncView();}
    public void CycleMode()=>SetMode((FollowMode)(((int)Mode+1)%3));
    public void SetDistance(float value){float next=Mathf.Clamp(value,.55f,2.2f);float radius=Mathf.Max(.01f,Offset.position.magnitude);float physical=transform.localScale.x;Offset=new Pose(Offset.position*(next/radius),Offset.rotation);Distance=next;scalePerMeter=physical/(Distance*UserScale);ApplyScale();}
    public void CycleDistance()=>SetDistance(Distance<1.6f?1.8f:Distance<2f?2.2f:1.4f);
    public void SetUserScale(float value){UserScale=Mathf.Clamp(value,MinScale,MaxScale);ApplyScale();}
    public void ApplyScale()=>transform.localScale=Vector3.one*(scalePerMeter*Distance*UserScale);
    public void SyncView(){if(view!=null)previousViewPosition=view.position;}
    public Quaternion ViewRotation()
    {
        if(view==null)return Quaternion.identity;
        var f=view.forward;float pitch=Mathf.Clamp(Mathf.Asin(Mathf.Clamp(f.y,-1,1))*Mathf.Rad2Deg,-20,20);
        return Quaternion.Euler(-pitch,Mathf.Atan2(f.x,f.z)*Mathf.Rad2Deg,0);
    }
    public Vector3 OffsetFrom(Quaternion heading) => Quaternion.Inverse(heading)*(transform.position-view.position);
    public void CaptureOffset() => CaptureOffset(ViewRotation());
    public void CaptureOffset(Quaternion heading)
    {
        referenceRotation=heading;
        Offset=new Pose(OffsetFrom(heading),Quaternion.identity);
        Distance=Mathf.Max(.01f,Offset.position.magnitude);scalePerMeter=transform.localScale.x/(Distance*UserScale);
        outsideTime=pressFreezeTime=0;moving=false;SyncView();
    }
    public void RestoreOptions(float distance,float size,Pose offset,FollowMode mode,float physicalScale=-1)
    {Distance=distance;UserScale=size;if(physicalScale>0)scalePerMeter=physicalScale/(distance*size);Offset=offset;referenceRotation=ViewRotation();SetMode(mode);ApplyScale();}
    public void ResetOptions(){scalePerMeter=defaultScalePerMeter;UserScale=1;Distance=.65f;Mode=FollowMode.Soft;SnapToView();}
    public void SnapToView()
    {
        referenceRotation=ViewRotation();Offset=new Pose(new Vector3(0,0,Distance),Quaternion.identity);
        ApplyOffset();outsideTime=pressFreezeTime=0;moving=false;SyncView();ApplyScale();
    }
    public void ResumeAtView()
    {
        referenceRotation = ViewRotation();
        outsideTime = pressFreezeTime = 0;
        moving = false;
        ApplyOffset();
    }
    public static Quaternion ComputeFacing(Vector3 panelPos, Vector3 eyePos, Quaternion fallback)
    {
        Vector3 d = panelPos - eyePos;
        float horizontal = Mathf.Sqrt(d.x * d.x + d.z * d.z);
        if (d.sqrMagnitude < .0025f || horizontal < .01f) return fallback;
        float yaw = Mathf.Atan2(d.x, d.z);
        float pitch = Mathf.Clamp(Mathf.Atan2(d.y, horizontal) * Mathf.Rad2Deg * .75f, -25f, 25f) * Mathf.Deg2Rad;
        Vector3 forward = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
        return Quaternion.LookRotation(forward, Vector3.up);
    }
    public void ApplyOffset(){var pos=view.position+referenceRotation*Offset.position;transform.SetPositionAndRotation(pos,ComputeFacing(pos,view.position,view.rotation));SyncView();}
    // Keep the held panel stationary while the user leans, without losing its delayed heading.
    public void SuspendMotion()
    {
        if (view.position!=previousViewPosition) CaptureOffset(referenceRotation);
    }
    public void Tick(float delta,bool interacting)
    {
        if(view==null)return;
        float elapsed=Mathf.Clamp(delta,0,.25f);delta=Mathf.Clamp(delta,0,.05f);
        var translation=view.position-previousViewPosition;SyncView();
        if(Mode==FollowMode.Fixed)return;
        transform.position+=translation;
        transform.rotation=ComputeFacing(transform.position,view.position,referenceRotation);
        // Hidden following panels still travel with the viewer. Reopening must not
        // discard movement accumulated while their Canvas was inactive.
        if(!gameObject.activeInHierarchy)return;
        pressFreezeTime=interacting?pressFreezeTime+elapsed:0;
        if(interacting&&pressFreezeTime<.6f){outsideTime=0;moving=false;return;}
        var desired=ViewRotation();float angle=Quaternion.Angle(referenceRotation,desired);
        float threshold=Mode==FollowMode.Quick?10:18;
        bool outside=angle>threshold;
        outsideTime=(outside||(outsideTime>0&&angle>threshold-4))?outsideTime+elapsed:0;
        if(outsideTime>=(Mode==FollowMode.Quick?.12f:.32f))moving=true;
        if(!moving)return;
        referenceRotation=Quaternion.RotateTowards(referenceRotation,desired,(Mode==FollowMode.Quick?90:55)*delta);
        // Rotate the entire offset at the same angular rate regardless of depth.
        transform.position=view.position+referenceRotation*Offset.position;
        transform.rotation=ComputeFacing(transform.position,view.position,referenceRotation);
        if(Quaternion.Angle(referenceRotation,desired)<1)
        {moving=false;outsideTime=0;}
    }
}
