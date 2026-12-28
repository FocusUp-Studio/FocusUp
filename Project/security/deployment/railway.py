#!/usr/bin/env python3
"""Environment-scoped immutable deployment. Never use service-wide connect/redeploy."""
from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

from release_policy import PolicyError, select_mode
from smoke import API_ORIGIN, WEB_ORIGIN, SHA, VERSION, NoRedirect, SmokeFailure, assert_health, check, fetch

ENDPOINT = "https://backboard.railway.app/graphql/v2"
IDENTITY = "https://github.com/FocusUp-Studio/FocusUp/.github/workflows/main.yml@refs/heads/main"
ISSUER = "https://token.actions.githubusercontent.com"
SERVICES = {"backend": "focusup-api", "frontend": "focusup-frontend"}
INSTANCE = """query Instance($service:String!,$environment:String!) {
  serviceInstance(serviceId:$service,environmentId:$environment) {
    serviceId environmentId serviceName numReplicas healthcheckPath
    source { image repo }
    domains { serviceDomains { domain targetPort } customDomains { domain targetPort } }
    latestDeployment { id status serviceId environmentId meta }
  }
}"""
ENVIRONMENT = """query Environment($id:String!) { environment(id:$id) { id name projectId } }"""
UPDATE = """mutation Update($environment:String!,$patch:EnvironmentConfig!) {
  environmentPatchCommit(environmentId:$environment,patch:$patch,commitMessage:"FocusUp immutable image release")
}"""
DEPLOY = """mutation Deploy($service:String!,$environment:String!) {
  serviceInstanceDeployV2(serviceId:$service,environmentId:$environment)
}"""
DEPLOYMENT = """query Deployment($id:String!) { deployment(id:$id) { id status serviceId environmentId meta } }"""


class GateError(RuntimeError):
    pass


def require(condition, message):
    if not condition:
        raise GateError(message)


def config(env=os.environ, command="preflight"):
    try:
        mode = select_mode(env)
    except PolicyError as error:
        raise GateError("Protected main and explicit production opt-in required") from error
    require(mode in ("deploy", "rollback") and (command == "preflight" or command == mode),
            "Railway operations require the matching production release path")
    keys = ("FOCUSUP_RAILWAY_PROJECT_ID", "FOCUSUP_RAILWAY_ENVIRONMENT_ID",
            "FOCUSUP_RAILWAY_BACKEND_ID", "FOCUSUP_RAILWAY_FRONTEND_ID")
    ids = [env.get(k, "") for k in keys]
    require(all(re.fullmatch(r"[a-f0-9-]{36}", i) for i in ids) and len(set(ids)) == 4,
            "Configure separate Railway project, environment and service IDs")
    ns = env.get("FOCUSUP_DOCKERHUB_NAMESPACE", "")
    require(re.fullmatch(r"[a-z0-9][a-z0-9_-]{1,29}", ns), "Approved Docker Hub namespace required")
    token = env.get("RAILWAY_TOKEN", "")
    require(bool(token), "Project-scoped Railway token missing")
    return ids[0], ids[1], {"backend": ids[2], "frontend": ids[3]}, ns, token


def validate_ref(image, namespace, component):
    prefix = f"{namespace}/{SERVICES[component]}@"
    require(isinstance(image, str) and re.fullmatch(r"(?:docker.io/)?" + re.escape(prefix) +
            r"sha256:[0-9a-f]{64}", image), f"{component}: immutable approved repository digest required")
    return image if image.startswith("docker.io/") else "docker.io/" + image


def validate_manifest(data, namespace):
    require(isinstance(data, dict) and set(data) == {"schema", "revision", "version", "backend", "frontend"}
            and data["schema"] == 1, "Invalid release manifest")
    require(isinstance(data["revision"], str) and SHA.fullmatch(data["revision"]) and
            isinstance(data["version"], str) and VERSION.fullmatch(data["version"]), "Malformed release identity")
    return {**data, **{component: validate_ref(data[component], namespace, component)
                      for component in SERVICES}}


def gql(token, query, variables):
    req = urllib.request.Request(ENDPOINT, method="POST",
          headers={"Content-Type": "application/json", "Project-Access-Token": token},
          data=json.dumps({"query": query, "variables": variables}).encode())
    try:
        with urllib.request.build_opener(NoRedirect()).open(req, timeout=20) as response:
            raw = response.read(1024 * 1024 + 1)
            require(len(raw) <= 1024 * 1024, "Railway response exceeds limit")
            result = json.loads(raw)
        require(isinstance(result, dict) and not result.get("errors") and isinstance(result.get("data"), dict),
                "Railway API rejected a request")
        return result["data"]
    except (OSError, ValueError) as error:
        raise GateError("Railway API unavailable or malformed") from error


def verify_signature(reference):
    # Do not emit untrusted signature payloads or token-bearing response logs.
    result = subprocess.run(["cosign", "verify", "--certificate-identity", IDENTITY,
                             "--certificate-oidc-issuer", ISSUER, reference],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
    require(result.returncode == 0, "Image signature verification failed")


class Railway:
    def __init__(self, settings, api=gql, verify=verify_signature, sleep=time.sleep):
        self.project, self.environment, self.services, self.namespace, self.token = settings
        self.api, self.verify, self.sleep = api, verify, sleep

    def request(self, query, variables):
        return self.api(self.token, query, variables)

    def instance(self, component):
        service = self.services[component]
        obj = self.request(INSTANCE, {"service": service, "environment": self.environment}).get("serviceInstance")
        require(isinstance(obj, dict) and obj.get("serviceId") == service and
                obj.get("environmentId") == self.environment and obj.get("serviceName") == SERVICES[component],
                f"{component}: Railway service identity mismatch")
        require(obj.get("healthcheckPath") == "/health", f"{component}: Railway healthcheck must be /health")
        if component == "backend":
            require(obj.get("numReplicas") == 1, "SQLite backend must have exactly one replica")
        domains = obj.get("domains") or {}
        entries = (domains.get("serviceDomains") or []) + (domains.get("customDomains") or [])
        hostname = (API_ORIGIN if component == "backend" else WEB_ORIGIN).removeprefix("https://")
        require(any(entry.get("domain") == hostname and entry.get("targetPort") == 8080
                    for entry in entries), f"{component}: reviewed public domain must target port 8080")
        source = obj.get("source") or {}
        require(not source.get("repo"), f"{component}: manually migrate source away from Git repository first")
        obj["reference"] = validate_ref(source.get("image"), self.namespace, component)
        return obj

    def verify_deployment(self, component, deployment):
        require(isinstance(deployment, dict) and deployment.get("id") and
                deployment.get("serviceId") == self.services[component] and
                deployment.get("environmentId") == self.environment,
                f"{component}: deployment identity mismatch")

    def verify_digest(self, component, deployment, reference):
        # The deployed-image digest is distinct from the configured source string.
        # If provider metadata is missing, fail closed instead of claiming proof.
        meta = deployment.get("meta") or {}
        require(isinstance(meta, dict) and meta.get("imageDigest") == reference.rsplit("@", 1)[1],
                f"{component}: Railway actual deployment image digest missing or mismatched")

    def preflight(self, request=fetch):
        environment = self.request(ENVIRONMENT, {"id": self.environment}).get("environment")
        require(isinstance(environment, dict) and environment.get("id") == self.environment and
                environment.get("projectId") == self.project and environment.get("name") == "production",
                "Railway production environment mismatch")
        previous = {"schema": 1}
        for component, origin in (("backend", API_ORIGIN), ("frontend", WEB_ORIGIN)):
            instance = self.instance(component)
            deployment = instance.get("latestDeployment")
            self.verify_deployment(component, deployment)
            require(deployment.get("status") == "SUCCESS", f"{component}: previous deployment is not successful")
            previous[component] = instance["reference"]
            self.verify_digest(component, deployment, instance["reference"])
            health = request(origin + "/health")
            try:
                data = json.loads(health.content)
                revision, version = data["revision"], data["version"]
            except (ValueError, KeyError, TypeError) as error:
                raise GateError(f"{component}: previous release identity unavailable") from error
            assert_health(health, revision, version, True, component)
            if "revision" in previous:
                require((revision, version) == (previous["revision"], previous["version"]),
                        "Existing services are not on the same release")
            previous.update(revision=revision, version=version)
        previous = validate_manifest(previous, self.namespace)
        # Do not deploy without a known signed rollback target.
        for component in SERVICES:
            self.verify(previous[component])
        return previous

    def transition(self, component, reference, expected_previous):
        instance = self.instance(component)
        require(instance["reference"] == expected_previous, f"{component}: source changed since preflight")
        old = instance.get("latestDeployment")
        self.verify_deployment(component, old)
        require(old.get("status") == "SUCCESS", f"{component}: concurrent deployment or outage")
        self.verify_digest(component, old, expected_previous)
        if reference == expected_previous:
            return old["id"]
        variables = {"service": self.services[component], "environment": self.environment}
        patch = {"services": {self.services[component]: {"source": {"image": reference}}}}
        update = self.request(UPDATE, {"environment": self.environment, "patch": patch}).get("environmentPatchCommit")
        require(isinstance(update, str) and bool(update),
                f"{component}: source update rejected")
        # Source updates can automatically schedule a deployment. Wait for a new ID;
        # explicitly deploy only if the source change did not schedule one.
        deployment_id = None
        for _ in range(15):
            self.sleep(2)
            instance = self.instance(component)
            require(instance["reference"] == reference, f"{component}: source digest readback mismatch")
            latest = instance.get("latestDeployment")
            self.verify_deployment(component, latest)
            if latest["id"] != old["id"]:
                deployment_id = latest["id"]
                break
        if deployment_id is None:
            deployment_id = self.request(DEPLOY, variables).get("serviceInstanceDeployV2")
            require(isinstance(deployment_id, str) and deployment_id != old["id"],
                    f"{component}: new deployment ID missing")
        for _ in range(90):
            deployment = self.request(DEPLOYMENT, {"id": deployment_id}).get("deployment")
            self.verify_deployment(component, deployment)
            require(deployment["id"] == deployment_id, f"{component}: deployment ID mismatch")
            state = deployment.get("status")
            if state == "SUCCESS":
                self.verify_digest(component, deployment, reference)
                latest = self.instance(component)
                require(latest["reference"] == reference and latest["latestDeployment"]["id"] == deployment_id,
                        f"{component}: deployed source or latest deployment changed")
                return deployment_id
            require(state in {"INITIALIZING", "QUEUED", "BUILDING", "DEPLOYING", "WAITING"},
                    f"{component}: deployment failed or requires operator intervention")
            self.sleep(5)
        raise GateError(f"{component}: deployment deadline exceeded")

    def deploy(self, release, previous, smoke=check):
        release = validate_manifest(release, self.namespace)
        previous = validate_manifest(previous, self.namespace)
        for component in SERVICES:
            self.verify(release[component])
        # Before changing anything, confirm both sources still match preflight.
        for component in SERVICES:
            require(self.instance(component)["reference"] == previous[component], "Source changed since preflight")
        for component in SERVICES:
            deployment_id = self.transition(component, release[component], previous[component])
            print(f"{component}: successful deployment {deployment_id} for requested immutable reference")
        # A digest readback alone is not sufficient; verify both baked versions and actual HTTP behavior.
        for _ in range(12):
            try:
                smoke(WEB_ORIGIN, API_ORIGIN, release["revision"], release["version"], True)
                return
            except SmokeFailure:
                self.sleep(5)
        raise GateError("Production smoke test failed; stop and review rollback manifest/schema compatibility")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("command", choices=("preflight", "deploy", "rollback"))
    p.add_argument("--previous", type=Path, required=True)
    p.add_argument("--release", type=Path)
    p.add_argument("--acknowledge-schema-compatible", action="store_true")
    args = p.parse_args()
    try:
        railway = Railway(config(command=args.command))
        if args.command == "preflight":
            previous = railway.preflight()
            args.previous.write_text(json.dumps(previous, indent=2) + "\n")
        else:
            require(args.release is not None, "Release manifest required")
            if args.command == "rollback":
                require(args.acknowledge_schema_compatible and os.environ.get("GITHUB_EVENT_NAME") == "workflow_dispatch",
                        "Manual rollback requires confirmed database schema compatibility")
            previous = json.loads(args.previous.read_text())
            release = json.loads(args.release.read_text())
            if args.command == "deploy":
                require(release.get("revision") == os.environ.get("GITHUB_SHA"), "Release does not match checked-out main commit")
            railway.deploy(release, previous)
    except (GateError, SmokeFailure, OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(f"Deployment gate failed: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
