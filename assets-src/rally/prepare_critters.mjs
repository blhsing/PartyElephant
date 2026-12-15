// node assets-src/rally/prepare_critters.mjs [--json]
import {readFileSync} from 'node:fs';
import {buildCritterMeshes, createCritterPose, swatches} from '../../web/play/js/rallycritters.mjs';

const rigs=JSON.parse(readFileSync(new URL('./critter_anims.json',import.meta.url),'utf8'));
const check=(ok,where)=>{if(!ok)throw new Error(where);};
for(const [kind,rig] of Object.entries(rigs)){
  const {parts,chains,loose,clips}=rig;
  for(const p of Object.keys(parts)){
    const seen=new Set();
    for(let parent=p;parent;parent=chains[parent]){
      check(!seen.has(parent)&&parts[parent]?.length===3,kind+' invalid chain at '+parent);
      seen.add(parent);
    }
  }
  for(const p of loose)check(parts[p],kind+' invalid release '+p);
  for(const [time,action,p] of rig.effects){
    check(time<=clips.hit.length&&time>=0&&(!p||parts[p]),kind+' invalid event '+action);
  }
  for(const required of ['idle','walk','hit','recover'])check(clips[required],kind+' missing '+required);
  const sample=createCritterPose(rig);
  for(const [part,matrix] of Object.entries(sample('hit',0))){
    check(parts[part].every((n,i)=>Math.abs(n-matrix[12+i])<1e-5),kind+'.'+part+' rest pivot');
  }
  for(const [name,{length,loop,tracks}] of Object.entries(clips)){
    for(let step=0;step<=80;step++){
      const pose=sample(name,length*step/80);
      for(const [part,m] of Object.entries(pose)){
        check(m.every(Number.isFinite),kind+'.'+name+'.'+part+' transform');
        for(let j=0;j<12;j+=4)
          check(Math.abs(Math.hypot(m[j],m[j+1],m[j+2])-1)<1e-5,kind+'.'+part+' scale');
      }
    }
    for(const [p,keys] of Object.entries(tracks)){
      const label=kind+'.'+name+'.'+p;
      check(p==='root'||parts[p],label);
      check(keys[0][0]===0&&keys.at(-1)[0]===length,label+' duration');
      keys.forEach((key,i)=>{
        check(key.length===(p==='root'?7:4)&&key.every(Number.isFinite),label+' key '+i);
        if(i)check(key[0]>keys[i-1][0],label+' order');
      });
      if(loop||name==='recover'){
        keys.at(-1).slice(1).forEach((v,i)=>{
          const delta=v-(loop?keys[0][i+1]:0);
          check(Math.abs(p==='root'&&i<3?delta:Math.sin(delta*.5))<.0001,label+' seam');
        });
      }
      if(name==='recover')check(keys[0].slice(1).every((x,i)=>x===clips.hit.tracks[p].at(-1)[i+1]),label+' start');
    }
  }
}

const counts={}, models={};
for(const quality of ['tv','lod','phone']){
  const level=buildCritterMeshes(rigs,undefined,quality);
  if(quality!=='phone')models[quality]=level;
  for(const [kind,parts] of Object.entries(level)){
    let vertices=0,triangles=0;
    for(const [p,m] of Object.entries(parts)){
      const n=m.positions.length/3,label=kind+'.'+p;
      check(n>0&&m.normals.length===n*3&&m.positions.every(Number.isFinite)&&m.normals.every(Number.isFinite),label+' positions');
      check(m.indices.length%3===0&&m.indices.every(i=>i>=0&&i<n),label+' indices');
      if(quality==='phone')check(m.colors.length===3*n&&n<=65535,label+' phone');
      else check(m.materials.length*3===m.indices.length&&m.materials.every(key=>swatches[key])&&
                 m.uvs.length===2*n&&m.uvs.every(u=>u>=0&&u<=1),label+' UV/material');
      vertices+=n;triangles+=m.indices.length/3;
    }
    (counts[kind]??={})[quality]=vertices+'v '+triangles+'t';
  }
}
if(process.argv.includes('--json'))process.stdout.write(JSON.stringify({swatches,models,counts}));
else console.table(counts);
