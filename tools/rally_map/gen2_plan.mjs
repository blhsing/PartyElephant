import {Path} from './gen2_lib.mjs'
const pi=Math.PI,rad=pi/180
export const TREE={x:80,z:-110}
export function plan(A=163,B=120){
const T=new Path(0,70,0)
T.fwd(110,'portal');T.fwd(60,'boreEnd')
const C={x:TREE.x,z:TREE.z+0}
// west point of the spiral circle is (0,-110): C.x - 50
const NS=27;for(let i=1;i<=NS;i++){const a=i*15*rad,r=80-30*i/NS;T.to(C.x-r*Math.cos(a),C.z-r*Math.sin(a),i===NS?'rampEnd':i===12?'rampMid':undefined)}
T.h=NS*15*rad
T.fwd(45);T.arc(35,50);T.fwd(14,'ledge0');T.arc(-25,90);T.fwd(8,'ledgeEnd')
T.arc(140,36);T.fwd(8);T.arc(-110,36);T.fwd(6);T.arc(85,38,'sbEnd')
T.fwd(20,'x1pre');T.fwd(30,'x1')
T.fwd(24,'x1post');T.arc(-85,70);T.fwd(26,'launch');T.fwd(60,'land')
T.arc(-75,60);T.fwd(26,'lake');T.arc(-50,64,'lakeEnd');T.fwd(24,'santa')
T.arc(-110,46);T.fwd(34,'belly');T.fwd(44,'flue0');T.fwd(36,'flue1')
T.fwd(B,'under');T.arc(40,100,'canal');T.fwd(A,'canal2');T.arc(30,100,'canal3');T.arc(80,60,'home0')
return T}
