local field = 0
local function debugger(command)
    uae_write_config('dbg "' .. command .. '"')
end

function on_uae_vsync()
    field = field + 1
    if field == 1 then
        debugger('v -1')
    end
    if field >= 2 and field <= 130 then
        for _, line in ipairs({64, 66}) do
            uae_log(string.format('CIA probe field=%d line=%d\n', field, line))
            debugger(string.format('Vl %d 2 0', line))
        end
    end
    if field ~= 131 then return end

    local file = assert(io.open('guest-winuae.csv', 'w'))
    local count = uae_peek_u16(0x020004)
    assert(uae_peek_u16(0x020000) == 0x4349 and uae_peek_u16(0x020002) == 0x4135)
    assert(count == uae_peek_u16(0x020006))
    for i = 0, count - 1 do
        local address = 0x020008 + i * 12
        local fields = {}
        for j = 0, 5 do
            fields[#fields + 1] = string.format('%04X', uae_peek_u16(address + 2 * j))
        end
        file:write(table.concat(fields, ','), '\n')
    end
    file:close()
    uae_write_config('SPC_QUIT 1')
end
