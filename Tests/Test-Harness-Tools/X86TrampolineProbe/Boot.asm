BITS 16
ORG 0x7C00

%ifndef TRAMP_LOAD_BASE
%define TRAMP_LOAD_BASE 0x7000
%endif

start:
	cli
	xor ax, ax
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov sp, 0x7C00
	mov [boot_drive], dl

	mov ah, 0x02
	mov al, 1
	mov ch, 0
	mov cl, 2
	mov dh, 0
	mov dl, [boot_drive]
	mov bx, TRAMP_LOAD_BASE
	int 0x13
	jc boot_failure

	; Prepare a 4 MiB identity map for the isolated transition test.
	xor eax, eax
	mov edi, 0x1000
	mov ecx, 1024
	cld
	rep stosd
	mov dword [0x1000], 0x2003

	mov edi, 0x2000
	mov eax, 3
	mov ecx, 1024
.build_page_table:
	stosd
	add eax, 0x1000
	loop .build_page_table

	mov dword [0x6000], 0x48544E44
	mov dword [0x6004], 1
	mov dword [0x6008], 32
	mov dword [0x600C], 0x2A
	mov dword [0x6010], 0x1000
	mov dword [0x6014], 0x8000
	mov dword [0x6018], 0x9000
	mov dword [0x601C], 0

%ifdef INVALID_VERSION
	mov dword [0x6004], 2
%endif

%ifdef INVALID_STACK
	mov dword [0x6018], 0x7F00
%endif

	; Enable A20 through the fast gate. The test map covers low memory only.
	in al, 0x92
	or al, 2
	and al, 0xFE
	out 0x92, al

	jmp (TRAMP_LOAD_BASE >> 4):0

boot_failure:
	mov dx, 0xE9
	mov al, 'B'
	out dx, al
.halt:
	hlt
	jmp .halt

boot_drive: db 0
	times 510 - ($ - $$) db 0
	dw 0xAA55
