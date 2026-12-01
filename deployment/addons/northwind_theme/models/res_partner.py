# -*- coding: utf-8 -*-
import re
from odoo import api, fields, models
from odoo.exceptions import ValidationError

class ResPartner(models.Model):
    _inherit = 'res.partner'

    vat = fields.Char(string="Cédula / RUC", help="Número de Cédula (10 dígitos) o RUC (13 dígitos)")
    mobile = fields.Char(string="Celular", help="Número de celular (10 dígitos)")

    company_type = fields.Selection(default='person')
    is_company = fields.Boolean(default=False)

    # resumen de cambio: poner ecuador y cedula por defecto al crear contactos nuevos
    country_id = fields.Many2one(
        default=lambda self: self.env.ref('base.ec', raise_if_not_found=False)
    )
    l10n_latam_identification_type_id = fields.Many2one(
        default=lambda self: self.env.ref('l10n_ec.ec_dni', raise_if_not_found=False)
    )

    x_rol = fields.Selection([
        ('admin', 'Administrador'),
        ('cajero', 'Cajero'),
    ], string="Rol del Usuario", default='cajero', tracking=True)

    # resumen de cambio: campos para bloquear cliente cuando compra pares > 100 y desbloquearlo en odoo
    x_bloqueado_compra = fields.Boolean(
        string="Bloqueado para Compras",
        default=False,
        help="Se activa automaticamente si intenta comprar productos pares diferentes por mas de 100 dolares"
    )
    x_desbloqueado_admin = fields.Boolean(
        string="Desbloqueado por Admin",
        default=False,
        help="Permite completar la compra luego de desbloquear al cliente en odoo"
    )

    # resumen de cambio: boton para bloquear al cliente manualmente desde odoo
    def action_bloquear_compra(self):
        for cliente in self:
            cliente.write({
                'x_bloqueado_compra': True,
                'x_desbloqueado_admin': False,
            })
        return True

    # resumen de cambio: boton para desbloquear al cliente desde odoo
    def action_desbloquear_compra(self):
        for cliente in self:
            cliente.write({
                'x_bloqueado_compra': False,
                'x_desbloqueado_admin': True,
            })
        return True

    is_admin = fields.Boolean(
        compute='_compute_is_admin',
        default=lambda self: self.env.user.has_group('base.group_system'),
        string="Es Administrador"
    )

    @api.depends_context('uid')
    def _compute_is_admin(self):
        is_adm = self.env.user.has_group('base.group_system')
        for record in self:
            record.is_admin = is_adm

    # resumen de cambio: algoritmo real para validar cedula ecuatoriana (10 digitos, modulo 10)
    def _validar_cedula_ecuatoriana(self, cedula):
        if not cedula or len(cedula) != 10 or not cedula.isdigit():
            return False
        if len(set(cedula)) == 1:
            return False
        provincia = int(cedula[0:2])
        if not ((1 <= provincia <= 24) or provincia == 30):
            return False
        tercer_digito = int(cedula[2])
        if tercer_digito >= 6:
            return False
        coeficientes = [2, 1, 2, 1, 2, 1, 2, 1, 2]
        suma = 0
        for i in range(9):
            valor = int(cedula[i]) * coeficientes[i]
            if valor >= 10:
                valor -= 9
            suma += valor
        residuo = suma % 10
        digito_verificador = 0 if residuo == 0 else (10 - residuo)
        return digito_verificador == int(cedula[9])

    # resumen de cambio: algoritmo real para validar ruc ecuatoriano (13 digitos)
    def _validar_ruc_ecuatoriano(self, ruc):
        if not ruc or len(ruc) != 13 or not ruc.isdigit():
            return False
        if len(set(ruc)) == 1:
            return False
        if ruc[10:13] == '000':
            return False
        provincia = int(ruc[0:2])
        if not ((1 <= provincia <= 24) or provincia == 30):
            return False
        tercer_digito = int(ruc[2])
        if tercer_digito < 6:
            return self._validar_cedula_ecuatoriana(ruc[:10])
        elif tercer_digito == 6:
            coef = [3, 2, 7, 6, 5, 4, 3, 2]
            suma = sum(int(ruc[i]) * coef[i] for i in range(8))
            residuo = suma % 11
            verif = 0 if residuo == 0 else (11 - residuo)
            return verif == int(ruc[8]) and ruc[9:13] != '0000'
        elif tercer_digito == 9:
            coef = [4, 3, 2, 7, 6, 5, 4, 3, 2]
            suma = sum(int(ruc[i]) * coef[i] for i in range(9))
            residuo = suma % 11
            verif = 0 if residuo == 0 else (11 - residuo)
            return verif == int(ruc[9])
        return False

    # validaciones estrictas de correo, celular y cedula ecuatoriana
    @api.constrains('email')
    def _check_email_format(self):
        email_regex = r'^[a-zA-Z0-9_.+-]+@[a-zA-Z0-9-]+\.[a-zA-Z0-9-.]+$'
        for partner in self:
            if partner.email and partner.email.strip():
                clean_email = partner.email.strip()
                if not re.match(email_regex, clean_email) or clean_email.endswith('.'):
                    raise ValidationError(f"⚠️ El correo electrónico '{partner.email}' es inválido. Formato requerido: usuario@dominio.com")

    @api.constrains('mobile')
    def _check_mobile_digits(self):
        for partner in self:
            if partner.mobile and partner.mobile.strip():
                digits = re.sub(r'[^0-9]', '', str(partner.mobile))
                if len(digits) != 10:
                    raise ValidationError("⚠️ El número de celular/teléfono debe tener exactamente 10 dígitos numéricos (ejemplo: 0991234567).")

    # resumen de cambio: validacion estricta de cedula ecuatoriana / ruc (digitos, algoritmo y no duplicada)
    @api.constrains('vat')
    def _check_vat_digits(self):
        for partner in self:
            if partner.vat and str(partner.vat).strip():
                raw_vat = str(partner.vat).strip()
                if not raw_vat.isdigit():
                    raise ValidationError("⚠️ La Cédula / RUC solo puede contener números, sin letras ni símbolos.")
                if len(raw_vat) == 10:
                    if not self._validar_cedula_ecuatoriana(raw_vat):
                        raise ValidationError(f"⚠️ La Cédula ecuatoriana '{raw_vat}' no es válida. Verifique provincia y dígito verificador.")
                elif len(raw_vat) == 13:
                    if not self._validar_ruc_ecuatoriano(raw_vat):
                        raise ValidationError(f"⚠️ El RUC ecuatoriano '{raw_vat}' no es válido. Verifique los 13 dígitos.")
                else:
                    raise ValidationError("⚠️ La Cédula debe tener exactamente 10 dígitos o el RUC 13 dígitos numéricos.")

                # verificar que la cedula no este repetida en otro contacto principal activo
                duplicado = self.sudo().search_count([
                    ('vat', '=', raw_vat),
                    ('id', '!=', partner.id),
                    ('parent_id', '=', False),
                    ('active', '=', True),
                ])
                if duplicado > 0:
                    raise ValidationError(f"⚠️ La Cédula / RUC '{raw_vat}' ya se encuentra registrada en otro contacto.")

    def _clean_partner_data(self, vals):
        if not isinstance(vals, dict):
            return vals

        # Celular: solo números, máximo 10 dígitos
        if 'mobile' in vals and vals['mobile']:
            vals['mobile'] = re.sub(r'[^0-9]', '', str(vals['mobile']))[:10]

        # Cédula / RUC: solo limpiar espacios externos para que la validacion rechace letras
        if 'vat' in vals and vals['vat']:
            clean_vat = str(vals['vat']).strip()
            vals['vat'] = clean_vat
            # ajustar automaticamente tipo de identificacion (10 -> cedula, 13 -> ruc)
            if clean_vat.isdigit() and len(clean_vat) == 13:
                ruc_type = self.env.ref('l10n_ec.ec_ruc', raise_if_not_found=False)
                if ruc_type:
                    vals['l10n_latam_identification_type_id'] = ruc_type.id
            elif clean_vat.isdigit() and len(clean_vat) == 10:
                dni_type = self.env.ref('l10n_ec.ec_dni', raise_if_not_found=False)
                if dni_type:
                    vals['l10n_latam_identification_type_id'] = dni_type.id

        # Nombre: sin números
        if 'name' in vals and vals['name']:
            vals['name'] = re.sub(r'[0-9]', '', str(vals['name'])).strip()

        # Correo: sin espacios
        if 'email' in vals and vals['email']:
            vals['email'] = str(vals['email']).strip().replace(' ', '')

        return vals

    @api.model_create_multi
    def create(self, vals_list):
        vals_list = [self._clean_partner_data(v) for v in vals_list]
        return super().create(vals_list)

    def write(self, vals):
        if 'x_rol' in vals and not self.env.user.has_group('base.group_system'):
            raise ValidationError("Solo un Administrador tiene autorización para modificar el rol de un usuario.")
        # resumen de cambio: si se activa o desactiva el bloqueo manualmente desde odoo, actualizar permiso
        if 'x_bloqueado_compra' in vals and 'x_desbloqueado_admin' not in vals:
            if vals['x_bloqueado_compra'] is False:
                vals['x_desbloqueado_admin'] = True
            elif vals['x_bloqueado_compra'] is True:
                vals['x_desbloqueado_admin'] = False
        vals = self._clean_partner_data(vals)
        return super().write(vals)


# resumen de cambio: habilitar botones bloquear y desbloquear tambien en Ajustes -> Usuarios
class ResUsers(models.Model):
    _inherit = 'res.users'

    def action_bloquear_compra(self):
        for usuario in self:
            usuario.partner_id.action_bloquear_compra()
        return True

    def action_desbloquear_compra(self):
        for usuario in self:
            usuario.partner_id.action_desbloquear_compra()
        return True
