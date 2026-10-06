local settings = require("config")
if not settings.Enabled or not settings.SessionConfigPath then
    print("[RegretPillProbe] disabled; configure a development session first")
    return
end
local config = dofile(settings.SessionConfigPath)
if not config.Enabled then return end
local json = require("json")
local collector = require("collector")
local sequence, pending, capturing = 0, nil, false
local error_logged = false
local read_error_logged = false
local separator = package.config:sub(1, 1)

local function read_file(path)
    if not path then return nil end
    local file = io.open(path, "rb")
    if not file then return nil end
    local content = file:read(4096)
    file:close()
    return content
end

local function active()
    local content = read_file(config.LeasePath)
    if not content then return false end
    local lines = {}
    for line in content:gmatch("[^\r\n]+") do lines[#lines + 1] = line end
    if #lines ~= 3 or lines[1] ~= "armed" or lines[2] ~= config.GameId or lines[3] ~= config.SessionId then return false end
    local heartbeat = tonumber(read_file(config.HeartbeatPath))
    local age = heartbeat and (os.time() - heartbeat) or 31
    return age >= 0 and age < 30
end

local function log_once(message)
    if not error_logged then print("[RegretPillProbe] " .. message); error_logged = true end
end

-- Disk operations run in LoopAsync; game object reads run in the game thread.
LoopAsync(math.max(250, settings.SampleIntervalMs or 500), function()
    if not active() then pending = nil; return true end
    local acknowledged = tonumber(read_file(config.AckPath)) or 0
    if sequence - acknowledged >= 128 then log_once("inbox full; sampling paused"); return false end
    if pending then
        pending.protocolVersion = 1
        pending.gameId = config.GameId
        pending.sessionId = config.SessionId
        pending.sequence = sequence + 1
        pending.gameBuild = config.GameBuild or "unknown"
        pending.adapterVersion = "ue4ss-probe/0.1.0"
        pending.isSynthetic = config.IsSynthetic == true
        pending.capabilities = json.array(pending.capabilities)
        pending.events = json.array(pending.events)
        local encoded, payload = pcall(json.encode, pending)
        if not encoded or #payload > 65536 then
            log_once("invalid or oversized snapshot"); pending = nil; return false
        end
        local destination = config.InboxPath .. separator .. string.format("%016d.json", sequence + 1)
        local temporary = destination .. ".tmp"
        local file, open_error = io.open(temporary, "wb")
        if not file then log_once(tostring(open_error)); return false end
        local written, write_error = file:write(payload)
        local closed, close_error = file:close()
        if not written or not closed then
            os.remove(temporary); log_once(tostring(write_error or close_error)); return false
        end
        local committed, commit_error = os.rename(temporary, destination)
        if not committed then log_once(tostring(commit_error)); return false end
        sequence = sequence + 1
        pending = nil
        error_logged = false
    end
    if not capturing then
        capturing = true
        local scheduled, schedule_error = pcall(ExecuteInGameThread, function()
            local ok, snapshot = pcall(collector.read)
            if ok then
                read_error_logged = false
                snapshot.observedAtUtc = os.date("!%Y-%m-%dT%H:%M:%SZ")
                pending = snapshot
            else
                -- Unknown state is explicit; a failed read cannot imply an unfinished task.
                pending = { phase = "unknown", capabilities = {}, facts = {}, events = {},
                    observedAtUtc = os.date("!%Y-%m-%dT%H:%M:%SZ") }
                if not read_error_logged then
                    print("[RegretPillProbe] object read failed: " .. tostring(snapshot))
                    read_error_logged = true
                end
            end
            capturing = false
        end)
        if not scheduled then capturing = false; log_once(tostring(schedule_error)) end
    end
    return false
end)
