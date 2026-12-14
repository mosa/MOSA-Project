BITS 16
ORG 0x7C00

%ifdef KERNEL_TRAMPOLINE
%define STATUS_ADDRESS 0x6018
%define STATUS_ONLINE 4
%else
%define STATUS_ADDRESS 0x500
%define STATUS_ONLINE 1
%endif

	cli
	xor ax, ax
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov sp, 0x7C00
	mov [boot_drive], dl
	mov bx, 0x7000
%ifdef KERNEL_TRAMPOLINE
	mov ax, 0x0202
%else
	mov ax, 0x0201
%endif
	mov cx, 0x0002
	xor dh, dh
	mov dl, [boot_drive]
	int 0x13
	jc disk_error
	cli
	lgdt [gdt_descriptor]
	mov eax, cr0
	or eax, 1
	mov cr0, eax
	jmp 0x08:protected_entry

disk_error:
	mov al, 'D'
	out 0xE9, al
	cli
	hlt
	jmp disk_error

BITS 32
protected_entry:
	mov ax, 0x10
	mov ds, ax
	mov es, ax
	mov ss, ax
	mov esp, 0x6C00
%ifdef KERNEL_TRAMPOLINE
	call 0x7200
%endif
	mov dword [STATUS_ADDRESS], 0
	mov eax, 1
	cpuid
	bt edx, 9
	jnc fail
	shr ebx, 24
	test ebx, ebx
	jnz fail
	mov ecx, 0x1B
	rdmsr
	test eax, 0x800
	jz fail
	test eax, 0x400
	jnz fail
	and eax, 0xFFFFF000
	cmp eax, 0xFEE00000
	jne fail
	test edx, edx
	jnz fail
	mov ebp, eax
	mov eax, [ebp + 0xF0]
	test eax, 0x100
	jz fail
	mov dword [ebp + 0x310], 0x01000000
	mov dword [ebp + 0x300], 0xC500
	call wait_icr
	jc fail
	mov cx, 11932
	call pit_delay
	mov dword [ebp + 0x310], 0x01000000
	mov dword [ebp + 0x300], 0x0500
	call wait_icr
	jc fail
	mov cx, 11932
	call pit_delay
	mov dword [ebp + 0x310], 0x01000000
	mov dword [ebp + 0x300], 0x0607
	call wait_icr
	jc fail
	mov cx, 239
	call pit_delay
	mov dword [ebp + 0x310], 0x01000000
	mov dword [ebp + 0x300], 0x0607
	call wait_icr
	jc fail
	mov ecx, 100000000
.wait_ap:
	cmp dword [STATUS_ADDRESS], STATUS_ONLINE
%ifdef EXPECT_REJECT
	je fail
	cmp dword [STATUS_ADDRESS], -1
	je pass
%else
	je pass
	cmp dword [STATUS_ADDRESS], -1
	je fail
%endif
	pause
	loop .wait_ap
	jmp fail

wait_icr:
	mov ecx, 10000000
.loop:
	test dword [ebp + 0x300], 0x1000
	jz .done
	pause
	loop .loop
	stc
	ret
.done:
	clc
	ret

pit_delay:
	in al, 0x61
	mov ah, al
	and al, 0xFC
	out 0x61, al
	mov al, 0xB0
	out 0x43, al
	mov al, cl
	out 0x42, al
	mov al, ch
	out 0x42, al
	mov al, ah
	and al, 0xFC
	or al, 1
	out 0x61, al
.wait:
	in al, 0x61
	test al, 0x20
	jz .wait
	mov al, ah
	out 0x61, al
	ret

pass:
	mov esi, pass_message
	jmp print
fail:
	mov esi, fail_message
print:
	lodsb
	test al, al
	jz halt
	out 0xE9, al
	jmp print
halt:
	cli
	hlt
	jmp halt

align 8
gdt:
	dq 0
	dq 0x00CF9A000000FFFF
	dq 0x00CF92000000FFFF
gdt_descriptor:
	dw 23
	dd gdt
boot_drive: db 0
pass_message: db 'PASS', 0
fail_message: db 'FAIL', 0

times 510 - ($ - $$) db 0
dw 0xAA55
