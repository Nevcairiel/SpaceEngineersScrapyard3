using System;
using Scrapyard.Engine.Prefabs;
using VRageMath;

namespace GroundProbe
{
    public static class RevisionProof
    {
        private static void Reject(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException ex)
            {
                Bits.Need(ex.Message.Contains(message),ex.Message);
                return;
            }
            throw new InvalidOperationException("Expected " + message);
        }

        public static void Witness()
        {
            Fixtures.RequireMap(60000,9500);
            Reject(() => Fixtures.RequireMap(60000,60000),"two distinct");
            Reject(() => Fixtures.RequireMap(9500,1000),"5 m");
            var b = new Basis { Step=5, Witness=new[] {
                Vector3D.Up*500,Vector3D.Up*450,Vector3D.Right*500,Vector3D.Right*455 } };
            var map = new Meter(new Sphere { Radius=450, SampleStep=5 });
            Bits.Need(b.Mismatch(null) == "missing provider");
            b.Step = 4;
            Bits.Need(b.Mismatch(map).StartsWith("wrong step",StringComparison.Ordinal) && map.Calls==0);
            b.Step = 5;
            string diagnostic = b.Mismatch(map);
            Bits.Need(diagnostic.Contains("index=1") && diagnostic.Contains("radialDeltaM=-5") &&
                diagnostic.Contains("separationM=5") && map.Calls == 2, diagnostic);
            b.Witness[1].Y = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(450) ^ 1L);
            diagnostic = b.Mismatch(map);
            Bits.Need(diagnostic.Contains("index=0") && diagnostic.Contains("queryBits=" + Bits.Coordinates(b.Witness[0])) &&
                diagnostic.Contains("expectedBits=" + Bits.Coordinates(b.Witness[1])) &&
                diagnostic.Contains("actualBits=" + Bits.Coordinates(Vector3D.Up*450)) && map.Calls==3,diagnostic);
            b.Witness[3] = Vector3D.Right * 450;
            Bits.Need(b.Mismatch(map)=="inconclusive witnesses" && map.Calls==3);
        }

        public static void Support()
        {
            var s = Fixtures.Synthetic(true);
            s.Planet = 10;
            s.Members = new long[] {1,2,3};
            s.Marks = new[] {new Mark { Wheel=2,Kind=1,Floor=20 }, new Mark { Wheel=3,Kind=1,Floor=20 }};
            s.Wheels = 2;
            var first = new Survey(3,1,s,null);
            Bits.Need(first.Record(new Packet()).Contains("deck=2 support=20"));
            Reject(() => new Survey(2,1,s,null),"terrain support");
            s.Marks[1].Kind=3;
            Reject(() => new Survey(3,1,s,first),"gap");
            s.Marks[1].Kind=2; s.Marks[1].Floor=10;
            Reject(() => new Survey(3,1,s,first),"Mixed");
            s.Marks[1].Kind=1; s.Marks[0].Floor=s.Marks[1].Floor=21;
            Reject(() => new Survey(3,1,s,first),"Support identity");
            s.Wheels=9;
            Reject(() => new Survey(3,1,s,first),"eight");
            s.Wheels=2; s.Marks=new[] {s.Marks[0]};
            Reject(() => new Survey(3,1,s,first),"Missing wheel");
            s.Wheels=1;
            Reject(() => new Survey(3,1,s,first),"count changed");
            Reject(() => new Survey(3,4,s,null),"Pinned grid");
            s.Members=new long[65]; s.Members[0]=1;
            Reject(() => new Survey(3,1,s,null),"64 members");
            Bits.Need(Reading.HubLoss(Vector3D.Zero,Vector3D.Right*0.02)==null &&
                Reading.HubLoss(Vector3D.Zero,Vector3D.Right*0.021).Contains("limitM=0.02"));
            Bits.Need(Reading.PoseLoss(MatrixD.Identity,MatrixD.CreateRotationY(0.002)).Contains("axisLimit=0.00175"));
        }

        private static Snapshot Static(float min)
        {
            var s=Fixtures.Synthetic(false);
            s.Def.GroundOffset=0;
            s.Def.Piece.Box=new BoundingBox(new Vector3(-3,min,-3),new Vector3(3,2,3));
            s.Def.Piece.Grids.Clear();
            foreach (float y in new[] {0.75f,0.445f,1.1f})
                s.Def.Piece.Grids.Add(new GridMeasure { Blocks=1, Box=new BoundingBox(
                    new Vector3(11,y,9),new Vector3(17,5,14)) });
            return s;
        }

        private static Job Fresh(Snapshot s,float offset)
        {
            var job = new Job(new Meter(new Plane()),Fit.Copy(s.Def,offset),s.Site,s.Facing);
            Bits.Need(job.Advance());
            return job;
        }

        public static void Copy()
        {
            var before=Static(0);
            var after=Static(-0.01f);
            var zero=Fresh(before,0).Result;
            Bits.Need(zero.Trace.Checks.Count==2 && zero.Rectangles==3);
            foreach (float value in new[] {0f,0.25f,-1f})
            {
                var r=zero.Evaluate(before.Def,value);
                Bits.Need(r.Rule==4 && r.Stop==(value < 0 ? 1 : 2) && r.Hash==Fresh(before,value).Fresh.Hash);
            }
            zero.Trace.Checks.RemoveAt(1);
            Reject(() => zero.Evaluate(before.Def,-1),"prefix");
            foreach (var arm in new[] {Arm.B,Arm.C,Arm.D})
            {
                var work=new Work(id => new Meter(new Plane())) { Current=() => true,
                    Select=(row,inspecting) => inspecting ? before : after };
                var p=new Packet { Row=Fixtures.Live, Mode=arm, Action=Op.Ask, Fallback=arm==Arm.D };
                work.Begin(p);
                var inspect=work.Tick();
                var sink=new Sink();
                int draft=sink.Change(inspect.Data.Answer);
                p.Step=7;
                work.Begin(p);
                var copy=work.Tick();
                Bits.Need(copy.Changed && copy.Data.Answer.Valid && copy.Data.Answer.Hash==Fresh(after,0).Fresh.Hash,
                    "Refreshed box mixed with retained geometry");
                Bits.Need(!sink.Deliver(draft,0,copy,true) && sink.Review && sink.Writes==0);
            }
        }

        public static void Expiry()
        {
            bool access=true;
            int cleanup=0;
            string last="";
            var guest=new Guest { Access=()=>access,Current=()=>true,Unbind=()=>cleanup++,Send=data=>{},
                Notice=text=>{},Log=text=>last=text };
            guest.Start(1);
            for (int i=0; i<599; i++) guest.Tick(16);
            Bits.Need(guest.Running);
            guest.Tick(16);
            Bits.Need(!guest.Running && last.Contains("Network timeout") && last.Contains("waitTicks=600") && cleanup==1);
            guest.Start(1);
            access=false;
            guest.Tick(16);
            Bits.Need(!guest.Running && last.Contains("Access lost") && cleanup==2);
            var owner=new object();
            var host=new Host { Authorized=id=>owner, StillBound=()=>true, Send=(id,bytes)=>{},
                Log=line=>last=line,Cleanup=()=>cleanup++ };
            host.Receive(1,new Packet { Action=Op.Start,Run=Guid.NewGuid() });
            for (int i=0; i<599; i++) host.Tick();
            Bits.Need(host.Running);
            host.Tick();
            Bits.Need(!host.Running && last.Contains("Server timeout") && last.Contains("waitTicks=600") && cleanup==3);
            host.Pin = index => { if (index == 3) throw new InvalidOperationException("Test pin failure"); };
            host.Receive(1,new Packet { Action=Op.Start, Run=Guid.NewGuid(), Row=2 });
            for (int i=0; i<3; i++) host.Tick();
            Reject(host.Tick,"Test pin failure");
            host.Fail("Test pin failure");
            Bits.Need(!host.Running && last.Contains("stage=pin fixture=3 name=GP Deck") &&
                !last.Contains("fixture=0") && cleanup==4,"Wrong setup fixture");
        }
    }
}
