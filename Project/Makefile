.PHONY: b bh d dv r backend-build frontend-build docker-ready test-db test-front e2etest-front lint-front format-front format-check-front type-check-front utest-back format-back format-check-back test-front-coverage utest-back-coverage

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
	cd ./Frontend/focusUp && npm run lint

format-front:
	cd ./Frontend/focusUp && npm run format

format-check-front:
	cd ./Frontend/focusUp && npm run format:check

type-check-front:
	cd ./Frontend/focusUp && npm run type-check && npx --no-install tsc -p tsconfig.e2e.json

utest-back:
	cd ./Backend/FocusUp.Tests && dotnet test --configuration Release

# Folder mode runs the SDK formatter without loading project build hosts.
# Generated build artifacts are excluded; all application and test C# is checked.
DOTNET_FORMAT_EXCLUDES := FocusUp/bin FocusUp/obj FocusUp.Tests/bin FocusUp.Tests/obj FocusUp.E2EHost/bin FocusUp.E2EHost/obj

format-back:
	cd Backend && dotnet format whitespace . --folder --exclude $(DOTNET_FORMAT_EXCLUDES)

format-check-back:
	cd Backend && dotnet format whitespace . --folder --exclude $(DOTNET_FORMAT_EXCLUDES) --verify-no-changes

utest-back-coverage:
	cd ./Backend/FocusUp.Tests && dotnet test --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory ../../coverage/backend

test-db:
	powershell.exe -NoProfile -ExecutionPolicy Bypass -File Database/run-tests.ps1
