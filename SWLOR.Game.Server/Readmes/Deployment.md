# SWLOR.Game.Server Deployment Documentation

This document provides comprehensive information about deploying and running the SWLOR.Game.Server project, including Docker configuration, environment setup, and production considerations.

## Overview

SWLOR.Game.Server is designed to run in a containerized environment using Docker, with support for different deployment environments (Development, Test, Production). The deployment system includes monitoring with Grafana and uses Redis for caching and data storage.

## Directory Structure

```
Docker/
├── docker-compose.yml          # Main Docker Compose configuration
├── Dockerfile                  # Container build instructions
├── swlor.env                   # Environment variables
├── settings.tml                # Application configuration
└── grafana-provisioning/       # Grafana dashboards and datasources
    ├── dashboards/
    └── datasources/
```

## Docker Configuration

### 1. Docker Compose Setup

The main deployment configuration is defined in `Docker/docker-compose.yml`. This file configures:

- **Redis**: Caching and data storage using `redislabs/redismod:latest`
- **Redis Commander**: Web interface for Redis management
- **SWLOR Server**: Main game server using `zunath/nwn-dotnet:8193.37.17-3` with the .NET 10 runtime and a dedicated non-root user
- **InfluxDB**: Time-series database for metrics storage
- **Grafana**: Monitoring and visualization dashboard

The configuration includes networking, volume mounts, and environment variable setup.

The .NET 10 packages in `Docker/Dockerfile` (`dotnet-runtime-10.0`, `dotnet-apphost-pack-10.0`, `dotnet-hostfxr-10.0`, `dotnet-runtime-deps-10.0`, `dotnet-host`) are pinned to one exact version (`10.0.14-1`, runtime 10.0.14) so the server runtime changes only on purpose. The pins match the current `8193.37.17-3` image. The next publish of this Dockerfile needs a new tag (the publish workflow refuses to replace an existing one), so bump `scripts/deployment/server-image.txt`, both compose files and `scripts/deployment/swlor-deploy.conf.example` together in the same change that publishes; the owner publishes the image. To change the runtime on purpose, update all five pins in that same change. `ServerImagePinTests` fails when a pin has no version or the tag differs between those files.

Before the game server starts, the one-shot `server-home-init` service runs `prepare-server-home.sh` as root with networking disabled. It gives UID/GID `1000:1000` ownership and write access to the mounted home directory, runtime data directories, and existing runtime configuration files. Docker bind mounts hide the ownership established in the image, so this preparation is required even for a freshly built image. The helper does not recursively modify HAKs, modules, TLK, binaries, Redis, or monitoring data. On Docker Desktop for Windows, where walking every file over the bind mount takes over a minute, the helper does one full pass, writes `.server-home-prepared`, and afterwards checks only the top-level data directories; delete that file to force another full pass after copying files in from the host. The game server remains non-root and starts only after preparation succeeds.

Rebuilding deploys both the Compose file and preparation script into `debugserver`. Recreate the stack through the Runner or `docker compose up`; merely restarting an old server container does not run its new initialization dependency. The engine-test launcher already performs its own ownership preparation and restoration.

### 2. Environment Configuration

Environment variables are configured in `Docker/swlor.env`. Key variables include:

- `SWLOR_ENVIRONMENT`: Controls server environment (development, test, production)
- `SWLOR_APP_LOG_DIRECTORY`: Log file location
- `NWNX_REDIS_HOST`: Redis connection string
- Database and external integration settings (including GitHub bug reporting)

### 3. Application Settings

The application uses `ApplicationSettings.cs` to manage configuration. This class:

- Reads environment variables for configuration
- Detects server environment automatically
- Provides centralized access to application settings
- Handles environment-specific behavior

## The .NET Entry

`SWLOR_DOTNET_ENTRY` in `swlor.env` picks how NWNX starts the game, and the `NWNX_DOTNET_ASSEMBLY`, `NWNX_DOTNET_ENTRYPOINT` and `NWNX_DOTNET_METHOD` lines next to it must match it (every tool that stages a server writes them; `DotnetEntryLayoutTests` pins the values).

| Entry | `dotnet/` holds | Used by |
|---|---|---|
| `host` | `SWLOR.Game.Host` and the files it needs; the game build in `dotnet/game/` | The development `swlor.env`, engine tests, the live client stack, `SWLOR.CLI -o`. The only entry that can hot reload (`HotReload.md`). |
| `native` | the game build, started by its own `ServerManager.Bootstrap` | Production. `scripts/deployment/swlor-deploy.sh` defaults to it (`SERVER_DOTNET_ENTRY=native` in `swlor-deploy.conf.example`) and leaves a native server's env file and layout as they were. |

Production stays on the native entry until the host is measured no slower under load (`EngineTesting.md`, "Combat load measurement"). Hot reload is off unless `SWLOR_HOT_RELOAD=true`, and the host refuses it when `SWLOR_ENVIRONMENT` is production, missing or misspelled, or when `SWLOR_GAME_COLLECTIBLE` is `false`; never set it on a production server. A production deployment needs nothing for reload: it restarts.

## Deployment Environments

### 1. Development Environment

**Purpose**: Local development and testing

**Configuration**:
- Environment: `development`
- Log directory: `./logs`
- Redis host: `localhost:6379`

**Features**:
- Detailed logging enabled
- Debug information available
- Debug symbols and stack traces
- Test data available

### 2. Test Environment

**Purpose**: Staging and testing before production

**Configuration**:
- Environment: `test`
- Log directory: `/app/logs`
- Redis host: `redis:6379`

**Features**:
- Production-like configuration
- Test data and scenarios
- Performance monitoring
- Integration testing

### 3. Production Environment

**Purpose**: Live game server

**Configuration**:
- Environment: `production`
- Log directory: `/app/logs`
- Redis host: `redis:6379`

**Features**:
- Optimized performance
- Minimal logging
- Security hardening
- High availability setup

## Monitoring and Logging

### 1. Grafana Dashboards

The deployment includes pre-configured Grafana dashboards for monitoring:

**Location**: `Docker/grafana-provisioning/dashboards/`

**Available Dashboards**:
- Server Performance
- Player Activity
- Combat Statistics
- Error Tracking
- Database Performance

### 2. Logging Configuration

Logging is handled by Serilog with multiple sinks. The configuration is defined in the application code and supports:

**Log Groups**:
- `LogGroup.Attack` - Combat-related logs
- `LogGroup.Ability` - Ability usage logs
- `LogGroup.Quest` - Quest progression logs
- `LogGroup.Error` - Error and exception logs
- `LogGroup.ChatCommand` - Staff chat commands: who ran them and through which character (player character, DM avatar, or possessed creature), their area and position, and the target
- `LogGroup.Loot` - Items players take from corpses, containers, creatures, and the ground, items staff (DMs, or authorized players on their characters) take out of player inventories, and loot table items created in a player's inventory, with who took them and where from

## Build and Deployment Process

The production host uses the guarded, manual-first deployment workflow in
[`scripts/deployment/README.md`](../../scripts/deployment/README.md). It builds
and validates a temporary HAK/TLK/module set in the existing NWSync repository
while the live server continues using separate permanent artifact directories.
The versioned server image is selected from the tracked deployment image file,
published once by the owner-approved `dockerhub-publish` GitHub Environment,
and pulled by every deployment host; deployment hosts do not build it locally.
After that host's `build.sh` generates the manifest, the workflow takes the
complete Compose project down, updates `NWN_NWSYNCHASH`, atomically moves the
new artifacts into the server tree, brings the project up, and health-checks
startup. The previous live set is retained until the health check passes and
is restored automatically on a failed cutover. The generic commands below
remain useful for local development but are not the production release
procedure.

### 1. Local Development

```bash
# Build the project
dotnet build

# Run with Docker Compose
docker-compose up --build

# Run in development mode
docker-compose -f docker-compose.dev.yml up
```

### 2. Production Deployment

```bash
# Build production image
docker build -t swlor-game-server:latest .

# Deploy with production config
docker-compose -f docker-compose.prod.yml up -d
```

### 3. Environment-Specific Configurations

Environment-specific configurations can be created by extending the base `docker-compose.yml` file. See the Docker directory for examples of development and production configurations.

## Service Components

### 1. Redis

**Purpose**: Caching and data storage

**Configuration**: Defined in `Docker/docker-compose.yml`

**Usage**: The application connects to Redis using the connection string specified in environment variables.

### 2. InfluxDB

**Purpose**: Time-series data storage for metrics

**Configuration**: Defined in `Docker/docker-compose.yml`

**Features**:
- Database: `nwn`
- Admin user and password configured
- UDP support enabled for metrics collection

### 3. Grafana

**Purpose**: Monitoring and visualization

**Configuration**: Defined in `Docker/docker-compose.yml`

**Access**: Web interface available on port 3000 with admin credentials

## Security Considerations

### 1. Network Security

**Port Configuration**:
- `5121/udp` - NWN server port
- `3000` - Grafana web interface
- `8081` - Redis Commander
- `8086` - InfluxDB HTTP API
- `8089` - InfluxDB UDP

**Firewall Rules**: Configure firewall to allow only necessary ports and restrict external access to monitoring interfaces.

### 2. Data Security

**Encryption**:
- Use TLS for external connections
- Encrypt sensitive data in Redis
- Secure database connections

**Access Control**:
- Use strong passwords for admin accounts
- Implement role-based access control
- Regular security audits

### 3. Container Security

**Best Practices**:
- Use minimal base images
- The SWLOR image runs NWN/NWNX as the dedicated numeric user `1000:1000`;
  the deployment script prepares only required writable bind-mount directories
  for that identity and keeps deployed artifacts root-owned
- Regularly update container images
- Scan images for vulnerabilities

## Performance Optimization

### 1. Resource Allocation

Configure resource limits and reservations in the Docker Compose file:

**Memory**: Set appropriate memory limits for each service
**CPU**: Configure CPU limits and reservations
**Storage**: Use appropriate volume configurations

### 2. Caching Strategy

**Redis Caching**: The application uses Redis for caching frequently accessed data
**Application Caching**: In-memory caching for session data and temporary storage

### 3. Database Optimization

**Connection Pooling**: Configure appropriate connection pool sizes
**Query Optimization**: Use indexed queries and optimize database operations

## Backup and Recovery

### 1. Data Backup

**Automated Backups**: Implement automated backup scripts for Redis and application data
**Database Backup**: Regular backups of application data and configuration

### 2. Recovery Procedures

**Redis Recovery**: Restore Redis data from backup files
**Application Recovery**: Restore application data and configuration from backups

## Troubleshooting

### 1. Common Issues

**Container Won't Start**: Check container logs and resource usage
**Connection Issues**: Verify network connectivity and service dependencies
**Performance Issues**: Monitor resource usage and application logs

### 2. Debugging

**Enable Debug Logging**: Set debug environment variables for detailed logging
**Access Container Shell**: Use Docker exec to access running containers
**Check Application Status**: Monitor application processes and logs

### 3. Monitoring

**Health Checks**: Configure health checks for all services
**Log Monitoring**: Monitor application and system logs for errors

## Scaling

### 1. Horizontal Scaling

**Multiple Instances**: Deploy multiple server instances with load balancing
**Load Balancing**: Use reverse proxy or load balancer for traffic distribution

### 2. Vertical Scaling

**Resource Scaling**: Increase memory and CPU allocation for services
**Database Scaling**: Optimize database performance and connection pooling

## Maintenance

### 1. Regular Maintenance

**Updates**: Regularly update container images and application code
**Cleanup**: Remove unused containers, images, and volumes

### 2. Monitoring

**Metrics Collection**: Monitor CPU, memory, network, and disk usage
**Alerting**: Set up alerts for resource usage and application errors

---

*This documentation should be updated when deployment configuration changes or new deployment processes are added.*
