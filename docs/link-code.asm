; The code in src/Link.cs (the hex text named Code), 0xad bytes. Bytes 50 to 57 are replaced by the mailbox address.

000  53                       push rbx
001  4881ec80000000           sub rsp, 0x80
008  48894c2420               mov qword ptr [rsp + 0x20], rcx
00d  4889542428               mov qword ptr [rsp + 0x28], rdx
012  4c89442430               mov qword ptr [rsp + 0x30], r8
017  4c894c2438               mov qword ptr [rsp + 0x38], r9
01c  0f11442440               movups xmmword ptr [rsp + 0x40], xmm0
021  0f114c2450               movups xmmword ptr [rsp + 0x50], xmm1
026  0f11542460               movups xmmword ptr [rsp + 0x60], xmm2
02b  0f115c2470               movups xmmword ptr [rsp + 0x70], xmm3
030  48bb0000000000000000     movabs rbx, 0
03a  65488b042548000000       mov rax, qword ptr gs:[0x48]
043  89433c                   mov dword ptr [rbx + 0x3c], eax
046  ff4338                   inc dword ptr [rbx + 0x38]
049  833b01                   cmp dword ptr [rbx], 1
04c  7529                     jne 0x77
04e  488b4b08                 mov rcx, qword ptr [rbx + 8]
052  488b4328                 mov rax, qword ptr [rbx + 0x28]
056  483908                   cmp qword ptr [rax], rcx
059  7516                     jne 0x71
05b  488b5310                 mov rdx, qword ptr [rbx + 0x10]
05f  4c8d4340                 lea r8, [rbx + 0x40]
063  488b4318                 mov rax, qword ptr [rbx + 0x18]
067  ffd0                     call rax
069  c70302000000             mov dword ptr [rbx], 2
06f  eb06                     jmp 0x77
071  c70303000000             mov dword ptr [rbx], 3
077  488b4c2420               mov rcx, qword ptr [rsp + 0x20]
07c  488b542428               mov rdx, qword ptr [rsp + 0x28]
081  4c8b442430               mov r8, qword ptr [rsp + 0x30]
086  4c8b4c2438               mov r9, qword ptr [rsp + 0x38]
08b  0f10442440               movups xmm0, xmmword ptr [rsp + 0x40]
090  0f104c2450               movups xmm1, xmmword ptr [rsp + 0x50]
095  0f10542460               movups xmm2, xmmword ptr [rsp + 0x60]
09a  0f105c2470               movups xmm3, xmmword ptr [rsp + 0x70]
09f  488b4320                 mov rax, qword ptr [rbx + 0x20]
0a3  4881c480000000           add rsp, 0x80
0aa  5b                       pop rbx
0ab  ffe0                     jmp rax
