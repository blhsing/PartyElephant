// Path toolkit for the Santa's Workshop Run generator: turtle waypoints -> closed centripetal Catmull-Rom -> evenly spaced control points.
const rad=Math.PI/180,{sin,cos,hypot,sqrt}=Math
export const round=v=>Math.round(v*1000)/1000

export class Path{
 constructor(x,z,h=0){this.x=x;this.z=z;this.h=h;this.wp=[{x,z,name:'start'}]}
 fwd(d,name){const n=Math.max(1,Math.ceil(d/28));for(let i=1;i<=n;i++){this.x+=sin(this.h)*d/n;this.z-=cos(this.h)*d/n;this.wp.push({x:this.x,z:this.z,name:i===n?name:undefined})}return this}
 arc(deg,r,name){const n=Math.max(2,Math.ceil(Math.abs(deg)/14)),da=deg*rad/n,sg=Math.sign(da)
  for(let i=1;i<=n;i++){const h=this.h;this.x+=sg*r*(cos(h)-cos(h+da));this.z+=sg*r*(sin(h)-sin(h+da));this.h=h+da;this.wp.push({x:this.x,z:this.z,name:i===n?name:undefined})}return this}
 to(x,z,name){this.x=x;this.z=z;this.wp.push({x,z,name});return this}
}

// centripetal Catmull-Rom through pts (closed or open), returns dense samples about every 'step' metres
export function dense(pts,closed,step=1,phantomA,phantomB){
 const n=pts.length,P=i=>closed?pts[(i%n+n)%n]:i<0?(phantomA||pts[0]):i>=n?(phantomB||pts[n-1]):pts[i]
 const out=[],segs=closed?n:n-1
 for(let i=0;i<segs;i++){
  const p0=P(i-1),p1=P(i),p2=P(i+1),p3=P(i+2)
  const e=(a,b)=>Math.max(1e-3,sqrt(hypot(b.x-a.x,b.z-a.z))),t0=0,t1=t0+e(p0,p1),t2=t1+e(p1,p2),t3=t2+e(p2,p3)
  const L=hypot(p2.x-p1.x,p2.z-p1.z),m=Math.max(2,Math.ceil(L/step))
  for(let k=0;k<m;k++){
   const t=t1+(t2-t1)*k/m
   const lerp=(a,b,ta,tb)=>({x:a.x+(b.x-a.x)*(t-ta)/(tb-ta),z:a.z+(b.z-a.z)*(t-ta)/(tb-ta)})
   const A1=lerp(p0,p1,t0,t1),A2=lerp(p1,p2,t1,t2),A3=lerp(p2,p3,t2,t3)
   const B1=lerp(A1,A2,t0,t2),B2=lerp(A2,A3,t1,t3),C=lerp(B1,B2,t1,t2)
   out.push({x:C.x,z:C.z,seg:i,k:k/m})
  }
 }
 if(!closed){const q=pts[n-1];out.push({x:q.x,z:q.z,seg:n-1,k:0})}
 let s=0
 for(let i=0;i<out.length;i++){if(i)s+=hypot(out[i].x-out[i-1].x,out[i].z-out[i-1].z);out[i].s=s}
 const last=out[out.length-1]
 const total=closed?s+hypot(out[0].x-last.x,out[0].z-last.z):s
 return {d:out,total}
}
export function at(D,s,closed){ // position and tangent at arc length s
 const d=D.d,n=d.length
 if(closed)s=((s%D.total)+D.total)%D.total
 let lo=0,hi=n-1
 while(hi-lo>1){const m=(lo+hi)>>1;if(d[m].s<=s)lo=m;else hi=m}
 let a=d[lo],b=lo+1<n?d[lo+1]:d[0],sb=lo+1<n?d[lo+1].s:D.total
 const f=sb>a.s?(s-a.s)/(sb-a.s):0
 return {x:a.x+(b.x-a.x)*f,z:a.z+(b.z-a.z)*f,hx:b.x-a.x,hz:b.z-a.z}
}
export function pchip(keys){ // keys sorted [s,y]; monotone cubic
 const n=keys.length,xs=keys.map(k=>k[0]),ys=keys.map(k=>k[1]),dl=[],m=new Array(n).fill(0)
 for(let i=0;i<n-1;i++)dl.push((ys[i+1]-ys[i])/Math.max(1e-6,xs[i+1]-xs[i]))
 for(let i=1;i<n-1;i++)m[i]=dl[i-1]*dl[i]<=0?0:2/(1/dl[i-1]+1/dl[i])
 m[0]=dl[0]*0.0;m[n-1]=0
 return s=>{
  if(s<=xs[0])return ys[0];if(s>=xs[n-1])return ys[n-1]
  let i=0;while(xs[i+1]<s)i++
  const h=xs[i+1]-xs[i],t=(s-xs[i])/h,t2=t*t,t3=t2*t
  return (2*t3-3*t2+1)*ys[i]+(t3-2*t2+t)*h*m[i]+(-2*t3+3*t2)*ys[i+1]+(t3-t2)*h*m[i+1]
 }
}
