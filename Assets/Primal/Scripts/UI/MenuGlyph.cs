using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MenuGlyph : MaskableGraphic
    {
        public enum Kind { Plus, Left, Right, Load, Create, Settings, Credits, Quit, Male, Female }
        public Kind kind;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect; var center = r.center;
            float radius = Mathf.Min(r.width, r.height) * .28f;
            if (kind == Kind.Male || kind == Kind.Female)
            {
                Vector2 P(float x, float y) => center + new Vector2(x, y) * radius;
                void L(float x, float y, float xx, float yy) => Stroke(vh, P(x,y), P(xx,yy));
                float cy = kind == Kind.Female ? .35f : -.25f;
                float cx = kind == Kind.Male ? -.25f : 0;
                for (int j = 0; j < 32; j++) {
                    float a = j * Mathf.PI / 16, b = (j+1) * Mathf.PI / 16;
                    L(cx + Mathf.Cos(a)*.65f, cy + Mathf.Sin(a)*.65f, cx + Mathf.Cos(b)*.65f, cy + Mathf.Sin(b)*.65f);
                }
                if (kind == Kind.Male) { L(.21f,.21f,1.05f,1.05f); L(.45f,1.05f,1.05f,1.05f); L(1.05f,1.05f,1.05f,.45f); }
                else { L(0,-.3f,0,-1.15f); L(-.4f,-.8f,.4f,-.8f); }
            }
            else if (kind >= Kind.Load)
            {
                Vector2 P(float x, float y) => center + new Vector2(x, y) * radius;
                void L(float x, float y, float xx, float yy) => Stroke(vh, P(x,y), P(xx,yy));
                if (kind == Kind.Settings)
                {
                    for (int j=0;j<24;j++) {float a=j*Mathf.PI/12, b=(j+1)*Mathf.PI/12; Stroke(vh, P(Mathf.Cos(a)*.65f,Mathf.Sin(a)*.65f), P(Mathf.Cos(b)*.65f,Mathf.Sin(b)*.65f));}
                    for(int j=0;j<8;j++){float a=j*Mathf.PI/4;Stroke(vh,P(Mathf.Cos(a)*.72f,Mathf.Sin(a)*.72f),P(Mathf.Cos(a),Mathf.Sin(a)));}
                }
                else if (kind == Kind.Credits) { L(-1,-1,-1,1);L(-1,1,.8f,1);L(.8f,1,.8f,-1);L(.8f,-1,-1,-1);L(-.5f,.4f,.35f,.4f);L(-.5f,-.2f,.35f,-.2f); }
                else if (kind == Kind.Quit) {L(-.2f,1,-1,1);L(-1,1,-1,-1);L(-1,-1,-.2f,-1);L(-.1f,0,1,0);L(.5f,.5f,1,0);L(1,0,.5f,-.5f);}
                else { L(-1,-1,-1,1);L(-1,1,1,1);L(1,1,1,-1);L(1,-1,-1,-1);
                    if(kind==Kind.Load){L(-.5f,1,-.5f,.2f);L(-.5f,.2f,.5f,.2f);L(.5f,.2f,.5f,1);L(-.5f,-1,-.5f,-.5f);L(-.5f,-.5f,.5f,-.5f);L(.5f,-.5f,.5f,-1);}
                    else {L(-.5f,0,.5f,0);L(0,-.5f,0,.5f);}
                }
            }
            else if (kind == Kind.Plus)
            {
                Stroke(vh, center + Vector2.left * radius, center + Vector2.right * radius);
                Stroke(vh, center + Vector2.down * radius, center + Vector2.up * radius);
            }
            else
            {
                float direction = kind == Kind.Left ? -1 : 1;
                var tip = center + new Vector2(direction * radius * .5f, 0);
                Stroke(vh, center + new Vector2(-direction * radius * .5f, radius), tip);
                Stroke(vh, tip, center + new Vector2(-direction * radius * .5f, -radius));
            }
        }
        void Stroke(VertexHelper vh, Vector2 a, Vector2 b)
        {
            var n = new Vector2(-(b-a).y, (b-a).x).normalized * 1.2f;
            int i = vh.currentVertCount;
            vh.AddVert(a-n, color, Vector2.zero); vh.AddVert(a+n, color, Vector2.zero);
            vh.AddVert(b+n, color, Vector2.zero); vh.AddVert(b-n, color, Vector2.zero);
            vh.AddTriangle(i, i+1, i+2); vh.AddTriangle(i, i+2, i+3);
        }
    }
}
