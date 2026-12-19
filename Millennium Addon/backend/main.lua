local millennium = require("millennium")
local fs = require("fs")
local json = require("json")
local appdata = os.getenv("APPDATA")
local base = appdata and fs.join(appdata, "Playnite", "ExtensionsData", "a1b2c3d4-e5f6-7890-1234-567890abcdef", "NonSteam")
local cached = {}
local lastStatus

---@ffi
---@param state string
---@return boolean
function panelStatus(state)
    if not base or type(state) ~= "string" or #state > 180 or state:find("[^%w _%-]") then return false end
    if state == lastStatus then return true end
    local path = fs.join(base, "addon-status.log")
    if fs.is_symlink(path) then return false end
    local file = io.open(path, "w")
    if not file then return false end
    file:write(os.date("!%Y-%m-%d %H:%M:%S UTC "), state)
    file:close()
    lastStatus = state
    return true
end

local function read(name, limit)
    local path = fs.join(base, name)
    if not fs.is_file(path) or fs.is_symlink(path) then return nil end
    local size = fs.file_size(path)
    if not size or size > limit then return nil end
    local file = io.open(path, "rb")
    if not file then return nil end
    local bytes = file:read(limit + 1)
    file:close()
    if not bytes or #bytes ~= size then return nil end
    local ok, data = pcall(json.decode, bytes)
    if ok and type(data) == "table" then return data end
end

local function text(value)
    return type(value) == "string" and value or ""
end

local function names(list)
    local result = {}
    if type(list) == "table" then
        for _, name in ipairs(list) do
            if text(name) ~= "" then table.insert(result, name) end
        end
    end
    return table.concat(result, ", ")
end

local function linked(guid, account, app)
    if not guid then return false end
    local link = read(guid .. ".json", 524288)
    return link and link.Account == account and link.Id == app and link.Game == guid and link.Snapshot == true
end

local function find(account, app)
    local key = tostring(account) .. "/" .. tostring(app)
    if linked(cached[key], account, app) then return cached[key] end
    for _, entry in ipairs(fs.list(base) or {}) do
        local guid = entry.name:match("^([%x%-]+)%.json$")
        if guid and #guid == 36 and entry.is_file and not entry.is_symlink and linked(guid, account, app) then
            cached[key] = guid
            return guid
        end
    end
end

local function num(value)
    return type(value) == "number" and value or nil
end

local function load(account, app)
    if not base or not fs.is_directory(base) or fs.is_symlink(base) then return "" end
    local guid = find(account, app)
    if not guid then return "" end
    local data = read(guid .. ".progress.json", 8388608)
    if not data or data.Game ~= guid or data.Id ~= app then return "" end
    local story = type(data.SuccessStory) == "table" and data.SuccessStory or {}
    local achievements = {}
    if type(story.Items) == "table" then
        for _, item in ipairs(story.Items) do
            if type(item) == "table" then
                local date = text(item.DateUnlocked)
                local secret = item.IsHidden == true and (date == "" or date:sub(1,4) == "0001")
                local prog = type(item.Progression) == "table" and item.Progression or nil
                local pVal = prog and num(prog.Value) or nil
                local pMax = prog and num(prog.Max) or nil
                table.insert(achievements, {
                    name = not secret and text(item.Name) or "",
                    description = not secret and text(item.Description) or "",
                    unlocked = date, hidden = secret,
                    icon = not secret and text(item.UrlUnlocked) or "",
                    lockedIcon = not secret and text(item.UrlLocked) or "",
                    percent = not secret and num(item.Percent) or nil,
                    progressValue = not secret and pVal or nil,
                    progressMax = not secret and pMax or nil
                })
            end
        end
    end
    local release = ""
    if type(data.ReleaseDate) == "string" then release = data.ReleaseDate
    elseif type(data.ReleaseDate) == "table" and type(data.ReleaseDate.ReleaseDate) == "string" then release = data.ReleaseDate.ReleaseDate end
    return json.encode({
        name = text(data.Name), description = text(data.Description),
        developers = names(data.Developers), publishers = names(data.Publishers),
        genres = names(data.Genres), releaseDate = release,
        playtime = num(data.Playtime) or 0, lastActivity = text(data.LastActivity),
        achievements = achievements
    })
end

---@ffi
---@param account number
---@param app number
---@return string
function getLocalProgress(account, app)
    if type(account) ~= "number" or account < 1 or account > 4294967295 or account % 1 ~= 0
        or type(app) ~= "number" or app < 2147483648 or app > 4294967295 or app % 1 ~= 0 then return "" end
    local ok, result = pcall(load, account, app)
    if not ok then return "error" end
    return result
end

return { on_load = function()
    pcall(panelStatus, "backend-ready")
    millennium.ready()
end }
