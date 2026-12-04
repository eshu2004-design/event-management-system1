
const roles=['Participant','Organiser','SuperAdmin'];
const uid=()=>crypto.randomUUID(), now=()=>Date.now(), iso=t=>new Date(t).toISOString();
  const cats=['Conference','Training','Workshop','Webinar','Hackathon','Cultural'].map((name,i)=>({name,id:i+1}));
  const accounts=roles.map(role=>({id:role,email:role.toLowerCase()+'@example.test',fullName:role==='SuperAdmin'?'Demo Admin':'Demo '+role,role}));
  const more=[["Product Leadership Roundtable", "The Commons · Mumbai", "Compare product decisions and trade-offs in a facilitated discussion.", 1, 32], ["Photography Field Lab", "Cubbon Park · Bengaluru", "Practice framing and natural light on a guided photo walk.", 3, 18], ["Jazz After Hours", "Black Box Theatre · Delhi", "An intimate evening of live jazz with a local quartet.", 6, 85], ["Data Storytelling Studio", "Learning Centre · Chennai", "Turn a dataset into a clear visual story with guided exercises.", 2, 28], ["Climate Tech Live", "Online webinar", "Meet founders working on energy storage and urban mobility.", 4, 120], ["Creative Coding Jam", "Maker Space · Kochi", "Prototype an interactive artwork with designers and developers.", 5, 36]];
  function initial(){
    const titles=['Design Systems Workshop','Cloud Engineering Forum','Open Source Sprint'];
    return {users:structuredClone(accounts),events:titles.map((title,i)=>({id:'event-'+i,title,organiser:'Organiser',description:['Build a component library in a hands-on studio session.','Meet engineers and discuss practical architecture decisions.','Pair with a maintainer and make your first contribution.'][i],venue:['Bengaluru · Studio 3','Hyderabad · Convention Hall','Pune · Innovation Lab'][i],categoryId:[3,1,5][i],startsAt:iso(now()+(7+i)*864e5),endsAt:iso(now()+(7+i)*864e5+108e5),registrationDeadline:iso(now()+(6+i)*864e5),capacity:[1,60,16][i],waitlistEnabled:true,status:'Published'})),bookings:[],notices:[]};
  }
  function fail(message,code=400){throw Object.assign(Error(message),{code})}
  async function api(path,method,f,user,d){
    const userById=id=>d.users.find(u=>u.id===id), parts=path.split('/').filter(Boolean), event=id=>d.events.find(e=>e.id===id);
    const active=e=>d.bookings.filter(b=>b.eventId===e.id && b.status!=='Cancelled'), confirmed=e=>active(e).filter(b=>b.status==='Confirmed').length;
    const view=e=>({...e,confirmedCount:confirmed(e)}),notice=(b,text)=>d.notices.unshift({userId:b.userId,subject:text,createdAt:iso(now())});
    const promote=e=>{for(const b of active(e).filter(b=>b.status==='Waitlisted')){if(confirmed(e)>=e.capacity||Date.parse(e.registrationDeadline)<=now())break;b.status='Confirmed';notice(b,'Promoted from waitlist: '+e.title)}};
    if(path==='/categories')return cats;
    if(path==='/events')return d.events.filter(e=>e.status==='Published'&&Date.parse(e.endsAt)>now()).map(view);
    if(path==='/me'){if(method==='PUT')Object.assign(user,{fullName:f.fullName,phone:f.phone});return {...user,roles:[user.role]}}
    if(parts[0]==='participant'){
      if(user.role!=='Participant')fail('Participant access required.',403);
      if(parts[1]==='notifications')return d.notices.filter(n=>n.userId===user.id);
      if(path==='/participant/bookings')return d.bookings.filter(b=>b.userId===user.id).slice().reverse().map(b=>({...view(event(b.eventId)),...b}));
      const b=d.bookings.find(b=>b.id===parts[2]&&b.userId===user.id);
      if(parts[3]==='cancel'){
        if(!b)fail('Booking missing.',404);const e=event(b.eventId);if(b.status==='Cancelled'||now()>=Date.parse(e.startsAt)-864e5)fail('Cancellation window closed.',409);
        b.status='Cancelled';notice(b,'Booking cancelled: '+e.title);promote(e);return null;
      }
      const e=event(parts[2]);if(!e||e.status!=='Published'||now()>=Date.parse(e.registrationDeadline))fail('Registration has closed.',409);
      if(active(e).some(b=>b.userId===user.id))fail('You already have an active booking.',409);
      const status=confirmed(e)<e.capacity?'Confirmed':'Waitlisted';if(status==='Waitlisted'&&!e.waitlistEnabled)fail('Event is full.',409);
      const booking={id:uid(),eventId:e.id,userId:user.id,bookedAt:iso(now()),status,attended:null};d.bookings.push(booking);notice(booking,status+': '+e.title);return booking;
    }
    if(parts[0]==='admin'&&user.role==='SuperAdmin'){
      if(method==='GET')return d.users;if(!['Participant','Organiser'].includes(f.role)||userById(parts[2])?.role==='SuperAdmin')fail('Role change unavailable.');
      userById(parts[2]).role=f.role;return null;
    }
    if(parts[0]!=='manage'||user.role==='Participant')fail('Manager access required.',403);
    const managed=d.events.filter(e=>user.role==='SuperAdmin'||e.organiser===user.id);
    if(parts[1]==='reports')return managed.map(e=>({...view(e),waitlisted:active(e).filter(b=>b.status==='Waitlisted').length,attended:active(e).filter(b=>b.attended).length}));
    if(path==='/manage/events'&&method==='GET')return managed.map(view);
    let e=managed.find(e=>e.id===parts[2]);
    if(parts.length===2||method==='PUT'&&parts.length===3){
      if(!f.title?.trim()||!f.venue?.trim()||!(f.capacity>=1)||Date.parse(f.endsAt)<=Date.parse(f.startsAt)||Date.parse(f.registrationDeadline)>Date.parse(f.startsAt))fail('Check the event details, dates, and capacity.');
      if(parts[2]&&!e)fail('Event missing.',404);
      if(e&&f.capacity<confirmed(e))fail('Capacity is below existing bookings.',409);
      const fields=Object.fromEntries(['title','venue','categoryId','description','startsAt','endsAt','registrationDeadline','waitlistEnabled','capacity'].map(k=>[k,f[k]]));
      if(!e){e={id:uid(),organiser:user.id,status:'Draft'};d.events.push(e)}Object.assign(e,fields);promote(e);return view(e);
    }
    if(!e)fail('Event missing.',404);
    if(parts[3]==='publish'){if(e.status!=='Draft'||Date.parse(e.registrationDeadline)<=now())fail('Only open drafts can be published.');e.status='Published';return view(e)}
    if(parts[3]==='cancel'){e.status='Cancelled';active(e).forEach(b=>{b.status='Cancelled';notice(b,'Event cancelled: '+e.title)});return view(e)}
    if(parts[3]==='roster')return d.bookings.filter(b=>b.eventId===e.id).map(b=>({...userById(b.userId),...b}));
    if(parts[3]==='attendance'){const b=active(e).find(b=>b.id===parts[4]&&b.status==='Confirmed');if(!b)fail('Confirmed booking required.');b.attended=f.attended;return null}
    fail('Unknown request.',404);
  }

const key='venueflow-evaluation-v1';
function seed(){
  const data=initial();
  data.users.push({id:'guest2',role:'Participant',email:'second@example.test',fullName:'Second participant'},
    {id:'alex',role:'Participant',email:'alex@example.test',fullName:'Alex Rao'});
    more.forEach(([title,venue,description,categoryId,capacity],i)=>{
      const start=now()+(11+i*2)*864e5;
      data.events.push({id:'venueflow-'+i,title,venue,description,categoryId,capacity,organiser:'Organiser',status:'Published',startsAt:iso(start),endsAt:iso(start+108e5),registrationDeadline:iso(start-864e5),waitlistEnabled:true});
    });

  for (const [userId,eventId,attended] of [['Participant','event-1',null],['alex','event-1',true],['guest2','event-2',null]]){
    data.bookings.push({id:uid(),eventId,userId,attended,status:'Confirmed',bookedAt:iso(now())});
  }
  return data;
}
export async function evaluateAs(id,path,method,body){
  const data=JSON.parse(sessionStorage.getItem(key)||'null')||seed();
  const user=data.users.find(u=>u.id===id);
  if(!user || path.startsWith('/auth/')) throw Error('Exit demo to use a real account.');
  const result=await api(path,method,body||{},user,data);
  sessionStorage.setItem(key,JSON.stringify(data));
  return result;
}
