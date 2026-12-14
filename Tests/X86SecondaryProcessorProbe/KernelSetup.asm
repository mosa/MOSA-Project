BITS 32
ORG 0x7200

	cld
	xor eax, eax
	mov edi, 0x9000
	mov ecx, 4096
	rep stosd
	mov dword [0x9000], 0xA003
	mov dword [0x9FEC], 0xB003
%ifndef FAULT_APIC
	mov dword [0xB800], 0xFEE0001B
%endif
%ifdef BAD_APIC_BASE
	mov dword [0x9F00], 0xC003
	mov dword [0xC000], 0xFEE0001B
%endif
	mov edi, 0xA000
	mov eax, 3
	mov ecx, 1024
.map:
	stosd
	add eax, 4096
	loop .map
	mov dword [0x7054], 0x6000
	mov dword [0x6000], 0x41504D32
%ifdef BAD_VERSION
	mov dword [0x6004], 2
%else
	mov dword [0x6004], 1
%endif
%ifdef BAD_ID
	mov dword [0x6008], 2
	mov dword [0x6020], 2
%else
	mov dword [0x6008], 1
	mov dword [0x6020], 1
%endif
%ifdef NULL_CR3
	mov dword [0x600C], 0
%elifdef UNALIGNED_CR3
	mov dword [0x600C], 0x9001
%else
	mov dword [0x600C], 0x9000
%endif
%ifdef NULL_STACK
	mov dword [0x6010], 0
%else
	mov dword [0x6010], 0x5000
%endif
%ifdef BAD_STACK
	mov dword [0x6014], 0x5000
%elifdef SMALL_STACK
	mov dword [0x6014], 0x503C
%elifdef UNALIGNED_STACK
	mov dword [0x6014], 0x5FFF
%else
	mov dword [0x6014], 0x6000
%endif
%ifdef BAD_APIC_BASE
	mov dword [0x601C], 0xF0000000
%else
	mov dword [0x601C], 0xFEE00000
%endif
	ret

times 512 - ($ - $$) db 0
