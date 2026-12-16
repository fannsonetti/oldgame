using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ButtonFrame : MaskableGraphic
    {
        public float thickness = 1;
        public bool fadeRight;   // alpha falls to zero across the width, matching a gradient fill
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;float k=thickness;
            Quad(vh,r,r.xMin,r.yMin,r.width,k);Quad(vh,r,r.xMin,r.yMax-k,r.width,k);
            Quad(vh,r,r.xMin,r.yMin+k,k,r.height-2*k);
            if(!fadeRight)Quad(vh,r,r.xMax-k,r.yMin+k,k,r.height-2*k);
        }
        void Quad(VertexHelper vh,Rect r,float x,float y,float w,float h)
        {
            Color32 C(float px){Color32 c=color;if(fadeRight)c.a=(byte)(c.a*Mathf.Clamp01(1-(px-r.xMin)/r.width));return c;}
            int i=vh.currentVertCount;vh.AddVert(new Vector3(x,y,0),C(x),Vector2.zero);vh.AddVert(new Vector3(x,y+h,0),C(x),Vector2.zero);
            vh.AddVert(new Vector3(x+w,y+h,0),C(x+w),Vector2.zero);vh.AddVert(new Vector3(x+w,y,0),C(x+w),Vector2.zero);vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
        }
    }
}
