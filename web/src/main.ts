import 'zone.js';
import { evaluateAs } from '../src/evaluation.js';
import { bootstrapApplication } from '@angular/platform-browser';
import { Component, HostListener } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { DatePipe } from '@angular/common';

type Role='Participant'|'Organiser'|'SuperAdmin';
type Page='events'|'bookings'|'studio'|'reports'|'accounts'|'profile';
type AuthMode='login'|'register'|'forgot'|'reset';
interface Profile {email:string;fullName:string;phone:string|null;roles:Role[]}
interface Category {id:number;name:string}
interface EventFields {title:string;description:string;venue:string;categoryId:number;startsAt:string;endsAt:string;registrationDeadline:string;capacity:number;waitlistEnabled:boolean}
interface EventRow extends EventFields {id:string;status:string;confirmedCount:number}
interface Booking {id:string;eventId:string;title:string;venue:string;startsAt:string;status:string}
interface Report {id:string;title:string;capacity:number;confirmedCount:number;waitlisted:number;attended:number}
interface Person {id:string;fullName:string;email:string;role:Role}
interface Attendee {id:string;fullName:string;email:string;status:string;attended:boolean|null}
interface Session {accessToken:string;refreshToken:string}
const localDate=(value:Date|string|number)=>{const d=new Date(value);return new Date(d.valueOf()-d.getTimezoneOffset()*60000).toISOString().slice(0,16)};
const emptyEvent=():EventFields=>({title:'',description:'',venue:'',categoryId:1,startsAt:localDate(Date.now()+7*86400000),endsAt:localDate(Date.now()+7*86400000+7200000),registrationDeadline:localDate(Date.now()+6*86400000),capacity:30,waitlistEnabled:true});
@Component({selector:'events-app',standalone:true,imports:[FormsModule,DatePipe],templateUrl:'./app.html'})
class App {
  page:Page='events'; profile:Profile|null=null; events:EventRow[]=[]; categories:Category[]=[]; bookings:Booking[]=[];
  reports:Report[]=[]; users:Person[]=[]; roster:Attendee[]=[]; notices:{subject:string;createdAt:string}[]=[];
  query='';category=0; loading=false;busy=false;message='';error=''; auth:AuthMode|null=null; email='';password='';name='';resetCode='';
  form:EventFields|null=null; editing=''; selected:EventRow|null=null; rosterEvent:EventRow|null=null;confirmAction:(()=>Promise<void>)|null=null;confirmLabel='';
  private session:Session|null=null; private refresh:Promise<void>|null=null;
  demo = sessionStorage.getItem('venueflow-demo-role');
  chooseDemo(id:string){
    sessionStorage.setItem('venueflow-demo-role',id);
    location.reload();
  }
  exitDemo(){
    sessionStorage.removeItem('venueflow-demo-role');
    location.reload();
  }
  resetDemo(){
    sessionStorage.removeItem('venueflow-evaluation-v1');
    location.reload();
  }
  constructor(){void this.init()}
  async init(){
    if(this.demo){
      this.profile=await this.api<Profile>('/me');
      await this.go(this.admin?'accounts':this.manager?'studio':'events');
      return;
    }
    try{this.session=JSON.parse(sessionStorage.getItem('xyz-session')||'null');if(this.session)this.profile=await this.api('/me')}catch{this.save(null)}
    await this.go('events')}
  get manager(){return this.profile?.roles.some(r=>r==='SuperAdmin'||r==='Organiser')??false}
  get admin(){return this.profile?.roles.includes('SuperAdmin')??false}
  get participant(){return this.profile?.roles.includes('Participant')??false}
  get visible(){const q=this.query.toLowerCase().trim();return this.events.filter(e=>(!this.category||e.categoryId===this.category)&&(e.title+' '+e.venue+' '+e.description).toLowerCase().includes(q))}
  get totalSeats(){return this.reports.reduce((a,r)=>a+r.capacity,0)}
  total(key:'confirmedCount'|'waitlisted'|'attended'){return this.reports.reduce((a,r)=>a+r[key],0)}
  cat(id:number){return this.categories.find(c=>c.id===id)?.name||'Event'}
  held(id:string){return this.bookings.find(b=>b.eventId===id && b.status!=='Cancelled')}
  open(e:EventRow){return Date.parse(e.registrationDeadline)>Date.now() && (e.confirmedCount<e.capacity||e.waitlistEnabled)}
  private save(s:Session|null){this.session=s;if(s)sessionStorage.setItem('xyz-session',JSON.stringify(s));else{sessionStorage.removeItem('xyz-session');this.profile=null}}
  async api<T=unknown>(path:string,method='GET',body?:unknown,retry=true):Promise<T>{
    if(this.demo) return evaluateAs<T>(this.demo,path,method,body);
    const response=await fetch('/api/v1'+path,{method,headers:{'Content-Type':'application/json',...(this.session?{Authorization:'Bearer '+this.session.accessToken}:{})},body:body===undefined?undefined:JSON.stringify(body)});
    if(response.status===401 && this.session && retry && !path.startsWith('/auth/')){
      this.refresh??=this.api<Session>('/auth/refresh','POST',{refreshToken:this.session.refreshToken},false).then(s=>this.save(s)).catch(()=>{this.save(null);this.auth='login';throw Error('Please sign in again.')}).finally(()=>this.refresh=null);
      await this.refresh;return this.api(path,method,body,false);
    }
    const text=await response.text();let data:any;try{data=JSON.parse(text)}catch{data=null}
    if(!response.ok)throw Error(data?.detail||Object.values(data?.errors||{}).flat().join(' ')||(response.status===401?'Check your email and password.':data?.title||'Request failed.'));
    return data as T;
  }
  async load(){
    if(this.page==='events'||this.page==='studio'){this.categories=await this.api('/categories');this.events=await this.api(this.page==='studio'?'/manage/events':'/events')}
    if(this.participant && ['events','bookings'].includes(this.page))this.bookings=await this.api('/participant/bookings');
    if(this.page==='bookings')this.notices=await this.api('/participant/notifications');
    if(this.page==='reports')this.reports=await this.api('/manage/reports');
    if(this.page==='accounts')this.users=await this.api('/admin/users');
  }
  async go(p:Page){if(this.loading)return;this.page=p;this.close();this.query='';this.category=0;this.error='';this.message='';this.loading=true;
    try{await this.load()}catch(e){this.error=(e as Error).message}finally{this.loading=false}}
  async act(fn:()=>Promise<void>,msg=''){if(this.busy)return;this.busy=true;this.error='';this.message='';
    try{await fn();if(msg)this.message=msg}catch(e){this.error=(e as Error).message}finally{this.busy=false}}
  @HostListener('document:keydown.escape') close(){this.auth=null;this.form=null;this.selected=null;this.rosterEvent=null;this.confirmAction=null;this.password='';this.resetCode=''}
  sign(mode:AuthMode){this.close();this.auth=mode;this.error=''}
  login(){return this.act(async()=>{
    if(this.auth==='forgot'){await this.api('/auth/forgot-password','POST',{email:this.email});this.auth='reset';this.message='Check your email for the reset code.';return}
    if(this.auth==='reset'){await this.api('/auth/reset-password','POST',{email:this.email,token:this.resetCode,newPassword:this.password});this.sign('login');this.message='Password updated. Sign in to continue.';return}
    if(this.auth==='register')await this.api('/auth/register','POST',{email:this.email,password:this.password,fullName:this.name});
    this.save(await this.api('/auth/login','POST',{email:this.email,password:this.password}));this.profile=await this.api('/me');await this.go(this.manager?'studio':'events')
  })}
  logout(){return this.act(async()=>{try{await this.api('/auth/logout','POST',{refreshToken:this.session?.refreshToken})}finally{this.save(null);this.bookings=[];await this.go('events')}})}
  edit(e?:EventRow){this.close();this.error='';this.editing=e?.id||'';this.form=e?{...e,startsAt:localDate(e.startsAt),endsAt:localDate(e.endsAt),registrationDeadline:localDate(e.registrationDeadline)}:emptyEvent()}
  saveEvent(){return this.act(async()=>{const f=this.form!;await this.api('/manage/events'+(this.editing?'/'+this.editing:''),this.editing?'PUT':'POST',
    {...f,startsAt:new Date(f.startsAt).toISOString(),endsAt:new Date(f.endsAt).toISOString(),registrationDeadline:new Date(f.registrationDeadline).toISOString()});this.close();await this.load()},'Event saved.')}
  ask(label:string,fn:()=>Promise<void>){this.close();this.confirmLabel=label;this.confirmAction=fn}
  confirm(){const fn=this.confirmAction!;return this.act(async()=>{await fn();this.close();await this.load()},'Changes saved.')}
  eventAction(e:EventRow,action:string){this.ask((action==='publish'?'Publish ':'Cancel ')+e.title+'?',async()=>{await this.api('/manage/events/'+e.id+'/'+action,'POST')})}
  book(e:EventRow){if(!this.profile){this.sign('login');return}return this.act(async()=>{const r=await this.api<{status:string}>('/participant/events/'+e.id+'/book','POST');this.close();await this.load();this.message='Booking '+r.status.toLowerCase()+'.'})}
  cancel(b:Booking){this.ask('Cancel your booking for '+b.title+'?',async()=>{await this.api('/participant/bookings/'+b.id+'/cancel','POST')})}
  showRoster(e:EventRow){return this.act(async()=>{this.roster=await this.api('/manage/events/'+e.id+'/roster');this.rosterEvent=e})}
  attendance(a:Attendee,value:boolean){return this.act(async()=>{await this.api('/manage/events/'+this.rosterEvent!.id+'/attendance/'+a.id,'PUT',{attended:value});a.attended=value},'Attendance saved.')}
  changeRole(u:Person){const role=u.role==='Organiser'?'Participant':'Organiser';this.ask('Change '+u.fullName+' to '+role+'?',async()=>{await this.api('/admin/users/'+u.id+'/role','PUT',{role})})}
  saveProfile(){return this.act(async()=>{await this.api('/me','PUT',{fullName:this.profile!.fullName,phone:this.profile!.phone||null});this.profile=await this.api('/me')},'Profile updated.')}
  csv(name:string,rows:unknown[][]){const cell=(x:unknown)=>{let v=String(x??'');if(/^[=+@\-\t\r]/.test(v))v="'"+v;return '"'+v.replaceAll('"','""')+'"'};
    const url=URL.createObjectURL(new Blob([rows.map(r=>r.map(cell).join(',')).join('\r\n')],{type:'text/csv;charset=utf-8'}));const a=document.createElement('a');a.href=url;a.download=name+'.csv';a.click();setTimeout(()=>URL.revokeObjectURL(url),1000)}
  exportReports(){this.csv('event-report',[['Event','Capacity','Confirmed','Waitlisted','Attended'],...this.reports.map(r=>[r.title,r.capacity,r.confirmedCount,r.waitlisted,r.attended])])}
  exportRoster(){this.csv('attendance',[['Name','Email','Booking','Attended'],...this.roster.map(a=>[a.fullName,a.email,a.status,a.attended])])}
}
bootstrapApplication(App).catch(console.error);
