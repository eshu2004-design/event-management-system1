"""Create the Phase 0 Azure resource group and an email budget alert in the active subscription."""
import argparse
import datetime as dt
import json
import subprocess
from tempfile import TemporaryDirectory
from pathlib import Path

p=argparse.ArgumentParser()
p.add_argument("--region",required=True)
p.add_argument("--amount",type=int,required=True,help="Monthly budget in subscription billing currency")
p.add_argument("--email",required=True)
a=p.parse_args()
if a.amount<=0: p.error("Budget must be positive.")
def az(*args): return subprocess.check_output(["az",*args],text=True).strip()
sub=az("account","show","--query","id","-o","tsv")
group="rg-xyz-events"
az("group","create","-n",group,"-l",a.region)
scope=f"/subscriptions/{sub}/resourceGroups/{group}"
today=dt.date.today().replace(day=1)
body={"properties":{"category":"Cost","amount":a.amount,"timeGrain":"Monthly",
      "timePeriod":{"startDate":today.isoformat()+"T00:00:00Z","endDate":today.replace(year=today.year+1).isoformat()+"T00:00:00Z"},
      "notifications":{"Actual80":{"enabled":True,"operator":"GreaterThanOrEqualTo","threshold":80,"thresholdType":"Actual","contactEmails":[a.email]}}}}
with TemporaryDirectory() as tmp:
    path=Path(tmp)/"budget.json"
    path.write_text(json.dumps(body))
    az("rest","-m","put","-u",f"https://management.azure.com{scope}/providers/Microsoft.Consumption/budgets/ems-monthly?api-version=2023-05-01","--body","@"+str(path))
print("Resource group and monthly budget configured. Budget alerts are notifications, not spending caps.")
