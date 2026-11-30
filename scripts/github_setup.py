"""Run from repository root after gh auth login with repo, project and workflow access."""
import json
import subprocess
from pathlib import Path

def gh(*args, data=None):
    return subprocess.check_output(["gh", *args], text=True, input=json.dumps(data) if data else None).strip()

def records(*args):
    return json.loads(gh(*args))

owner = gh("api","user","--jq",".login")
name = "event-management-system"
repo = f"{owner}/{name}"
if not Path(".git").exists():
    readme = Path("README.md")
    badge = f"[![Foundation CI](https://github.com/{repo}/actions/workflows/ci.yml/badge.svg)](https://github.com/{repo}/actions/workflows/ci.yml)"
    readme.write_text(readme.read_text().replace("Individual Wipro",badge+"\n\nIndividual Wipro",1))
    subprocess.run(["git","init","-b","main"],check=True)
    subprocess.run(["git","add","."],check=True)
    subprocess.run(["git","commit","-m","Build tested Phase 0 and Phase 1 foundation"],check=True)
remote = subprocess.run(["git","remote","get-url","origin"],capture_output=True,text=True)
if remote.returncode:
    gh("repo","create",repo,"--private","--source=.","--remote=origin","--push")
elif gh("repo","view","--json","nameWithOwner","--jq",".nameWithOwner").lower()!=repo.lower():
    raise SystemExit("Current origin belongs to another repository.")
subprocess.run(["git","push","origin","main","main:refs/heads/develop"],check=True)
gh("api","-X","PUT",f"repos/{repo}/vulnerability-alerts")
for label,color in [("setup","657B83"),("foundation","137B69"),("backend","2469A0"),("frontend","8B4C83"),("cloud","A75326")]:
    gh("label","create",label,"--force","--color",color,"--repo",repo)
milestones=["Foundation","Core backend","Frontend","Cloud and demo"]
existing=records("api",f"repos/{repo}/milestones?state=all&per_page=100")
for title in milestones:
    if not any(m["title"]==title for m in existing):
        gh("api",f"repos/{repo}/milestones","-f",f"title={title}")
projects=records("project","list","--owner",owner,"--format","json")["projects"]
board=next((p for p in projects if p["title"]=="Event Management System"),None)
if board is None:
    board=records("project","create","--owner",owner,"--title","Event Management System","--format","json")
number=str(board["number"])
gh("project","link",number,"--owner",owner,"--repo",repo)
issues={i["title"]:i["url"] for i in records("issue","list","--repo",repo,"--state","all","--limit","500","--json","title,url")}
for item in json.loads(Path("docs/backlog.json").read_text()):
    step=item["step"]
    phase=int(step[0])
    title=f"{step} {item['task']}"
    url=issues.get(title) or gh("issue","create","--repo",repo,"--title",title,"--body",f"Roadmap step {step}. Attach verification evidence before closing.",
                              "--label",["setup","foundation","backend","frontend","cloud"][phase],"--milestone",milestones[max(phase-1,0)])
    gh("project","item-add",number,"--owner",owner,"--url",url)
# Solo maintainer can merge after CI without a second reviewer.
for action,args in [
    ("main branch protection",("api","-X","PUT",f"repos/{repo}/branches/main/protection","--input","-")),
    ("secret scanning",("api","-X","PATCH",f"repos/{repo}","--input","-"))
]:
    payload=({"required_status_checks":{"strict":True,"contexts":["verify"]},"enforce_admins":True,
              "required_pull_request_reviews":None,"restrictions":None} if action.startswith("main") else
             {"security_and_analysis":{"secret_scanning":{"status":"enabled"},"secret_scanning_push_protection":{"status":"enabled"}}})
    try: gh(*args,data=payload)
    except subprocess.CalledProcessError: print(f"Account plan or permissions prevented {action}. Review Settings on GitHub.")
print(gh("repo","view",repo,"--json","url","--jq",".url"))
