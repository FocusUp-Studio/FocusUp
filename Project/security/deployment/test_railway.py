"""No external calls: mock Railway, signatures and runtime smoke."""
import unittest
from copy import deepcopy
from railway import Railway, GateError, validate_manifest, config, UPDATE, INSTANCE, DEPLOYMENT, DEPLOY, ENVIRONMENT

OLD, NEW = "a" * 64, "b" * 64
SERVICES = {"backend": "be", "frontend": "fe"}
NS = "example"
def manifest(digest, revision):
    return {"schema": 1, "revision": revision * 40, "version": "1.2.3",
            "backend": "docker.io/example/focusup-api@sha256:" + digest,
            "frontend": "docker.io/example/focusup-frontend@sha256:" + digest}

class Fake:
    def __init__(self, auto=True):
        self.old, self.new = manifest(OLD, "a"), manifest(NEW, "b")
        self.auto = auto
        self.verified, self.updates, self.smoke = [], [], []
        self.instances = {}
        self.deployment_counter = 0
        for key, sid in SERVICES.items():
            self.instances[sid] = {"serviceId": sid, "serviceName": "focusup-api" if key == "backend" else "focusup-frontend",
                "environmentId": "env", "numReplicas": 1, "healthcheckPath": "/health",
                "source": {"image": self.old[key], "repo": None},
                "domains": {"serviceDomains": [{"domain": "focusup-api.up.railway.app" if key == "backend" else "www.focusup.ch", "targetPort": 8080}]},
                "latestDeployment": {"id": "old-" + sid, "status": "SUCCESS", "serviceId": sid, "environmentId": "env", "meta": {"imageDigest": "sha256:" + OLD}}}
    def create(self, sid):
        self.deployment_counter += 1
        d = self.instances[sid]["latestDeployment"]
        d["id"] = f"new-{sid}-{self.deployment_counter}"
        d["meta"]["imageDigest"] = self.instances[sid]["source"]["image"].rsplit("@", 1)[1]
        return d["id"]
    def api(self, token, query, variables):
        if query == INSTANCE:
            return {"serviceInstance": deepcopy(self.instances[variables["service"]])}
        if query == ENVIRONMENT:
            return {"environment":{"id":"env","name":"production","projectId":"project"}}
        if query == UPDATE:
            assert variables["environment"] == "env"
            patch = variables["patch"]
            assert set(patch) == {"services"} and len(patch["services"]) == 1
            sid, update = next(iter(patch["services"].items()))
            assert set(update) == {"source"} and set(update["source"]) == {"image"}
            self.updates.append((sid, update["source"]["image"]))
            self.instances[sid]["source"] = update["source"]
            if self.auto: self.create(sid)
            return {"environmentPatchCommit": "patch"}
        if query == DEPLOY:
            return {"serviceInstanceDeployV2":self.create(variables["service"])}
        if query == DEPLOYMENT:
            return {"deployment":deepcopy(next(v["latestDeployment"] for v in self.instances.values()
                if v["latestDeployment"]["id"] == variables["id"]))}
        raise AssertionError(query)
    def railway(self):
        return Railway(("project", "env", SERVICES, NS, "test-token"),
                       api=self.api, verify=self.verified.append, sleep=lambda x: None)
    def verify_smoke(self,*args):
        self.smoke.append(args)

class Tests(unittest.TestCase):
    def test_reject_mutable_reference_and_unapproved_namespace(self):
        for image in ("example/focusup-api:latest","other/focusup-api@sha256:"+OLD,
                      "example/focusup-api@sha256:"+OLD+"/suffix"):
            m=manifest(OLD,"a");m["backend"]=image
            with self.assertRaises(GateError): validate_manifest(m, NS)
    def test_refuse_unauthorized_context(self):
        with self.assertRaises(GateError): config({})
    def test_update_uses_only_exact_environment_and_digest(self):
        f=Fake();f.railway().deploy(f.new, f.old, smoke=f.verify_smoke)
        self.assertEqual(f.verified,[f.new["backend"],f.new["frontend"]])
        self.assertEqual(f.updates,[("be",f.new["backend"]),("fe",f.new["frontend"])])
        self.assertEqual(f.smoke[0][2:4], (f.new["revision"],f.new["version"]))
    def test_explicit_deploy_if_no_automatic_deploy(self):
        f=Fake(auto=False);f.railway().deploy(f.new,f.old,smoke=f.verify_smoke)
        self.assertEqual(f.deployment_counter,2)
    def test_source_race_fails_before_mutation(self):
        f=Fake();f.instances["fe"]["source"]["image"]=f.new["frontend"]
        with self.assertRaises(GateError): f.railway().deploy(f.new,f.old,smoke=f.verify_smoke)
        self.assertEqual(f.updates,[])
    def test_missing_health_or_extra_replica_fails_before_mutation(self):
        for key,value in (("healthcheckPath","/"),("numReplicas",2)):
            f=Fake();f.instances["be"][key]=value
            with self.assertRaises(GateError): f.railway().deploy(f.new,f.old,smoke=f.verify_smoke)
            self.assertEqual(f.updates,[])
    def test_failed_signature_stops_all_mutations(self):
        f=Fake();railway=f.railway()
        def bad(_): raise GateError("bad signature")
        railway.verify=bad
        with self.assertRaises(GateError): railway.deploy(f.new,f.old,smoke=f.verify_smoke)
        self.assertEqual(f.updates,[])
    def test_explicit_prior_digest_rollback_and_matching_smoke(self):
        f=Fake();railway=f.railway()
        railway.deploy(f.new,f.old,smoke=f.verify_smoke)
        railway.deploy(f.old,f.new,smoke=f.verify_smoke)
        self.assertEqual(f.updates[-2:],[("be",f.old["backend"]),("fe",f.old["frontend"])])
        self.assertEqual(f.smoke[-1][2:4],(f.old["revision"],f.old["version"]))
    def test_deployed_digest_mismatch_fails(self):
        f=Fake();orig=f.api
        def wrong(token,query,variables):
            data=orig(token,query,variables)
            if query == DEPLOYMENT: data["deployment"]["meta"]["imageDigest"]="sha256:"+OLD
            return data
        railway=f.railway();railway.api=wrong
        with self.assertRaises(GateError): railway.deploy(f.new,f.old,smoke=f.verify_smoke)
        self.assertEqual(len(f.updates),1)
        self.assertFalse(f.smoke)
    def test_deployment_identity_mismatch_fails(self):
        f=Fake();orig=f.api
        def wrong(token,query,variables):
            data=orig(token,query,variables)
            if query == DEPLOYMENT: data["deployment"]["environmentId"]="wrong"
            return data
        railway=f.railway();railway.api=wrong
        with self.assertRaises(GateError): railway.deploy(f.new,f.old,smoke=f.verify_smoke)
        self.assertEqual(len(f.updates),1)
        self.assertFalse(f.smoke)

if __name__ == "__main__": unittest.main()
