local json = {}
local array_marker = {}
function json.array(values) return setmetatable(values or {}, array_marker) end

local function quote(value)
    local escapes = { ['"'] = '\\"', ['\\'] = '\\\\', ['\b'] = '\\b',
        ['\f'] = '\\f', ['\n'] = '\\n', ['\r'] = '\\r', ['\t'] = '\\t' }
    return '"' .. value:gsub('[%z\1-\31\\"]', function(c)
        return escapes[c] or string.format('\\u%04x', string.byte(c))
    end) .. '"'
end

local function encode(value, depth)
    if depth > 32 then error("JSON nesting limit") end
    local kind = type(value)
    if kind == "nil" then return "null" end
    if kind == "string" then return quote(value) end
    if kind == "boolean" then return value and "true" or "false" end
    if kind == "number" then
        if value ~= value or value == math.huge or value == -math.huge then error("Non-finite number") end
        -- The C locale is used by UE4SS. Normalize a decimal comma defensively.
        return tostring(value):gsub(",", ".")
    end
    if kind ~= "table" then error("Unsupported JSON value: " .. kind) end
    local parts = {}
    if getmetatable(value) == array_marker then
        for index = 1, #value do parts[index] = encode(value[index], depth + 1) end
        return "[" .. table.concat(parts, ",") .. "]"
    end
    local keys = {}
    for key in pairs(value) do
        if type(key) ~= "string" then error("Object keys must be strings") end
        keys[#keys + 1] = key
    end
    table.sort(keys)
    for index, key in ipairs(keys) do parts[index] = quote(key) .. ":" .. encode(value[key], depth + 1) end
    return "{" .. table.concat(parts, ",") .. "}"
end
function json.encode(value) return encode(value, 0) end
return json
