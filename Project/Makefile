.PHONY: b bh d dv r backend-build frontend-build docker-ready test-db test-front-coverage utest-back-coverage

# check if docker desktop is active
docker-ready:
	@powershell.exe -NoProfile -Command "docker info *> $$null; if ($$LASTEXITCODE -ne 0) { docker desktop start --timeout 120; if ($$LASTEXITCODE -ne 0) { exit $$LASTEXITCODE } }; docker info *> $$null; exit $$LASTEXITCODE"

# compose build
b: docker-ready
	docker compose -f compose.yml -f compose.dev.yml up --build

# compose build hidden
bh: docker-ready
	docker compose -f compose.yml -f compose.dev.yml up --build -d

# build backend
build-back:
	docker build --target production -t focusup-backend:test ./Backend/FocusUp

# build frontend
build-front: docker-ready
	docker compose -f compose.yml up -d --force-recreate frontend

# up
u: docker-ready
	docker compose -f compose.dev.yml up

# stop
s: docker-ready
	docker compose stop

# down
d: docker-ready
	docker compose down

# down with volume
dv: docker-ready
	docker compose down -v

# restart
r: dv b 

# restart hidden
rh: dv bh 

test-front:
	cd ./Frontend/focusUp && npm run test:unit -- --run --maxWorkers=2

test-front-coverage:
	cd ./Frontend/focusUp && npm run test:coverage

e2etest-front:
	cd ./Frontend/focusUp && npm run test:e2e -- --headed

lint-front:
	cd ./Frontend/focusUp && npx oxlint . && npx eslint .
	
utest-back:
	cd ./Backend/FocusUp.Tests && dotnet test

utest-back-coverage:
	cd ./Backend/FocusUp.Tests && dotnet test --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory ../../coverage/backend

test-db:
	powershell.exe -NoProfile -ExecutionPolicy Bypass -File Database/run-tests.ps1
