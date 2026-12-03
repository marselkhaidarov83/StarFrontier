const fs=require('fs'),path=require('path');
const calc=function calc(){
const conv=(a,b)=>{let o=Array(a.length+b.length-1).fill(0);for(let i=0;i<a.length;i++)for(let j=0;j<b.length;j++)o[i+j]+=a[i]*b[j];return o};
const mean=d=>d.reduce((s,p,i)=>s+p*i,0),prob=(d,k)=>d.slice(k).reduce((a,b)=>a+b,0);
const drops=[[[1,2,.31],[2,4,.41],[3,6,.51],[4,8,.61],[5,10,.71]],[[2,3,.32],[4,6,.42],[6,9,.52],[8,12,.62],[10,15,.72]]];
function actor(level,pickup){let a=[1];for(let [lo,hi,p] of drops[level-1]){let x=Array(hi+1).fill(0);x[0]=1-p*pickup;for(let i=lo;i<=hi;i++)x[i]=p*pickup/(hi-lo+1);a=conv(a,x)}return a}
function mix(ds){return Array(Math.max(...ds.map(d=>d.length))).fill(0).map((_,i)=>ds.reduce((s,d)=>s+(d[i]||0),0)/ds.length)}
const rows=[];for(let q of [.1,.2,.3,.5]){let one=actor(1,q),two=actor(2,q),g1=mix([conv(one,one),conv(conv(one,one),one)]),g2=conv(mix([one,conv(one,one)]),mix([conv(two,two),conv(conv(two,two),two)]));for(let [l,g] of [[1,g1],[2,g2]]){let a=[1];for(let n=1;n<=12;n++){a=conv(a,g);if(Math.abs(a.reduce((s,p)=>s+p,0)-1)>1e-8)throw Error("probability mass");rows.push({l,q,n,mean:mean(a),p5:prob(a,5),p9:prob(a,9),p29:prob(a,29)})}}}return {drops,rows}
};
fs.writeFileSync(path.join(__dirname,'startup_astralite_exact_v0_24.json'),JSON.stringify(calc(),null,2)+'\n');
